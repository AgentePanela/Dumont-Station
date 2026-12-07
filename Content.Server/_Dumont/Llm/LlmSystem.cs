using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Dumont.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._Dumont.Llm;

public enum LlmStatus
{
    Ok,

    /// <summary>
    /// Every provider is over its tokens per rate limit
    /// </summary>
    RateLimited,

    /// <summary>
    /// Every provider that could answer threw an error.
    /// </summary>
    Failed,

    /// <summary>
    /// No provider is configured.
    /// </summary>
    Disabled,
}

public sealed record LlmResult(LlmStatus Status, string? Text, string? Provider, string? Error, TimeSpan Took);

/// <summary>
/// Sends prompts to the primary provider and falls back to the reserve one.
/// </summary>
public sealed partial class LlmSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IHttpClientHolder _http = default!;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private sealed class Slot(ILlmProvider provider, int tpm)
    {
        public readonly ILlmProvider Provider = provider;
        public readonly int Tpm = tpm;
        public readonly Queue<(TimeSpan Time, int Tokens)> Used = new();
    }

    private readonly List<Slot> _slots = new();
    private bool _dirty = true;

    public override void Initialize()
    {
        base.Initialize();

        foreach (var cvar in new[]
                 {
                     DumontCVars.LlmPrimaryUrl, DumontCVars.LlmPrimaryModel, DumontCVars.LlmPrimaryKey, DumontCVars.LlmPrimaryReasoning,
                     DumontCVars.LlmReserveUrl, DumontCVars.LlmReserveModel, DumontCVars.LlmReserveKey, DumontCVars.LlmReserveReasoning,
                 })
        {
            Subs.CVar(_cfg, cvar, _ => _dirty = true);
        }

        Subs.CVar(_cfg, DumontCVars.LlmPrimaryTpm, _ => _dirty = true);
        Subs.CVar(_cfg, DumontCVars.LlmReserveTpm, _ => _dirty = true);
    }

    /// <summary>
    /// Names of the providers in the order they are tried, for admin views.
    /// </summary>
    public IEnumerable<string> Providers
    {
        get
        {
            Rebuild();
            foreach (var slot in _slots)
                yield return slot.Provider.Name;
        }
    }

    public async Task<LlmResult> Complete(LlmRequest request)
    {
        Rebuild();
        var started = _timing.RealTime;

        if (_slots.Count == 0)
            return new LlmResult(LlmStatus.Disabled, null, null, "no LLM provider configured", TimeSpan.Zero);

        var estimate = Estimate(request);
        var limited = false;
        string? error = null;

        foreach (var slot in _slots)
        {
            if (!HasBudget(slot, estimate))
            {
                limited = true;
                continue;
            }

            try
            {
                using var cancel = new CancellationTokenSource(Timeout);
                var response = await slot.Provider.Complete(request, cancel.Token);
                slot.Used.Enqueue((_timing.RealTime, response.TotalTokens > 0 ? response.TotalTokens : estimate));
                return new LlmResult(LlmStatus.Ok, response.Text, slot.Provider.Name, error, _timing.RealTime - started);
            }
            catch (Exception e)
            {
                error = $"{slot.Provider.Name}: {e.Message}";
                Log.Warning($"LLM call failed, {error}");
            }
        }

        var status = limited ? LlmStatus.RateLimited : LlmStatus.Failed;
        return new LlmResult(status, null, null, error ?? "over the tokens per minute budget", _timing.RealTime - started);
    }

    private bool HasBudget(Slot slot, int tokens)
    {
        if (slot.Tpm <= 0)
            return true;

        var now = _timing.RealTime;
        while (slot.Used.TryPeek(out var used) && now - used.Time > Window)
            slot.Used.Dequeue();

        var spent = 0;
        foreach (var used in slot.Used)
            spent += used.Tokens;

        return spent + tokens <= slot.Tpm;
    }

    // about 4 characters per token, plus room for the answer
    private static int Estimate(LlmRequest request)
    {
        var chars = 0;
        foreach (var message in request.Messages)
            chars += message.Content.Length;

        return chars / 4 + request.MaxTokens;
    }

    private void Rebuild()
    {
        if (!_dirty)
            return;

        _dirty = false;
        _slots.Clear();
        Add("primary", DumontCVars.LlmPrimaryUrl, DumontCVars.LlmPrimaryModel, DumontCVars.LlmPrimaryKey, DumontCVars.LlmPrimaryReasoning, DumontCVars.LlmPrimaryTpm);
        Add("reserve", DumontCVars.LlmReserveUrl, DumontCVars.LlmReserveModel, DumontCVars.LlmReserveKey, DumontCVars.LlmReserveReasoning, DumontCVars.LlmReserveTpm);
    }

    private void Add(string name, CVarDef<string> url, CVarDef<string> model, CVarDef<string> key, CVarDef<string> reasoning, CVarDef<int> tpm)
    {
        var urlValue = _cfg.GetCVar(url);
        var modelValue = _cfg.GetCVar(model);
        if (urlValue.Length == 0 || modelValue.Length == 0)
            return;

        var provider = new OpenAiCompatProvider($"{name} ({modelValue})", _http.Client, urlValue, modelValue, _cfg.GetCVar(key), _cfg.GetCVar(reasoning));
        _slots.Add(new Slot(provider, _cfg.GetCVar(tpm)));
    }
}
