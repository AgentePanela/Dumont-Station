using System.Linq;
using System.Text;
using Content.Server._Dumont.Llm;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Pinpointer;
using Content.Shared._Dumont.CCVar;
using Content.Shared.Access.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Dumont.Verity;
public sealed partial class VeritySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LlmSystem _llm = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;

    // if a reply never comes back, she can think again after this
    private static readonly TimeSpan RateLimitRetry = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();

        InitializePerception();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var gap = TimeSpan.FromSeconds(_cfg.GetCVar(DumontCVars.VerityMinGap));
        var query = EntityQueryEnumerator<VerityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Thinking)
                continue;

            var due = now >= comp.NextThink || comp.Addressed && now >= comp.LastThink + gap;
            if (!due)
                continue;

            // nobody around and nothing new: save the quota
            if (comp.Heard.Count == 0 && comp.Friend == null)
            {
                comp.NextThink = now + ThinkInterval();
                continue;
            }

            Think((uid, comp));
        }
    }

    private TimeSpan ThinkInterval() => TimeSpan.FromSeconds(_cfg.GetCVar(DumontCVars.VerityThinkInterval));

    private async void Think(Entity<VerityComponent> ent)
    {
        var comp = ent.Comp;
        comp.Thinking = true;
        comp.Addressed = false;
        comp.LastThink = _timing.CurTime;
        comp.NextThink = _timing.CurTime + ThinkInterval();

        var heard = comp.Heard.ToList();
        comp.Heard.Clear();

        LlmResult result;
        try
        {
            result = await _llm.Complete(BuildRequest(ent, heard));
        }
        catch (Exception e)
        {
            Log.Error($"Verity {ToPrettyString(ent)} could not think: {e}");
            result = new LlmResult(LlmStatus.Failed, null, null, e.Message, TimeSpan.Zero);
        }

        // she may be gone, or polymorphed, by the time the answer comes
        if (TerminatingOrDeleted(ent) || !TryComp(ent, out comp))
            return;

        comp.Thinking = false;
        Remember(comp, heard);

        if (result.Status != LlmStatus.Ok || result.Text == null)
        {
            // keep what she heard for the next try
            comp.Heard.InsertRange(0, heard);
            if (result.Status == LlmStatus.RateLimited)
                comp.NextThink = _timing.CurTime + RateLimitRetry;
            else
                Log.Warning($"Verity {ToPrettyString(ent)} got no answer ({result.Status}): {result.Error}");
            return;
        }

        if (!VerityReply.TryParse(result.Text, out var reply, out var error))
        {
            Log.Warning($"Verity {ToPrettyString(ent)} could not read the answer: {error}");
            return;
        }

        if (error != null)
            Log.Debug($"Verity {ToPrettyString(ent)} answer had problems: {error}");

        Execute((ent, comp), reply);
    }

    private void Remember(VerityComponent comp, IEnumerable<string> lines)
    {
        comp.Memory.AddRange(lines);
        if (comp.Memory.Count > comp.MemorySize)
            comp.Memory.RemoveRange(0, comp.Memory.Count - comp.MemorySize);
    }

    private LlmRequest BuildRequest(Entity<VerityComponent> ent, List<string> heard)
    {
        var context = new StringBuilder();
        context.AppendLine(Loc.GetString("verity-context-time", ("time", _timing.CurTime.ToString("hh\\:mm"))));
        context.AppendLine(Loc.GetString("verity-context-place", ("place", Place(ent))));

        if (ent.Comp.Friend is { } owner && Exists(owner))
        {
            var key = _mobState.IsDead(owner) ? "verity-context-owner-dead" : "verity-context-owner-alive";
            context.AppendLine(Loc.GetString(key, ("owner", Describe(owner)), ("place", Place(owner))));
        }
        else
        {
            context.AppendLine(Loc.GetString("verity-context-no-owner"));
        }

        var people = Nearby(ent).Select(Describe).ToList();
        context.AppendLine(people.Count == 0
            ? Loc.GetString("verity-context-nobody")
            : Loc.GetString("verity-context-people", ("people", string.Join("; ", people))));

        if (ent.Comp.Memory.Count > 0)
        {
            context.AppendLine();
            context.AppendLine(Loc.GetString("verity-context-memory"));
            foreach (var line in ent.Comp.Memory)
                context.AppendLine($"- {line}");
        }

        context.AppendLine();
        context.AppendLine(Loc.GetString("verity-context-new"));
        if (heard.Count == 0)
            context.AppendLine($"- {Loc.GetString("verity-context-nothing")}");
        foreach (var line in heard)
            context.AppendLine($"- {line}");

        context.AppendLine();
        context.AppendLine("""
            Answer with one JSON object and nothing else:
            {"say": text to say or null, "channel": "local" | "radio" | "nanozap", "target": nanozap number to write to or null for your owner,
             "action": "none" | "follow" | "stay", "reason": one short sentence on why, only admins see it}
            Say nothing (say null) when you have nothing worth saying.
            """);

        return new LlmRequest(
        [
            LlmMessage.System(Loc.GetString("verity-system-prompt")),
            LlmMessage.User(context.ToString()),
        ], MaxTokens: 600);
    }

    private IEnumerable<EntityUid> Nearby(EntityUid uid)
    {
        var range = CompOrNull<VerityComponent>(uid)?.SeeRange ?? 7f;
        foreach (var other in _lookup.GetEntitiesInRange<ActorComponent>(Transform(uid).Coordinates, range))
        {
            if (other.Owner != uid && !_mobState.IsDead(other))
                yield return other.Owner;
        }
    }

    private string Describe(EntityUid uid)
    {
        var name = Identity.Name(uid, EntityManager);
        return _idCard.TryFindIdCard(uid, out var id) && id.Comp.LocalizedJobTitle is { } job
            ? $"{name} ({job})"
            : name;
    }

    private string Place(EntityUid uid)
    {
        return _navMap.TryGetNearestBeacon(uid, out var beacon, out _) && beacon.Value.Comp.Text is { } text
            ? FormattedMessage.RemoveMarkupPermissive(text)
            : Loc.GetString("verity-place-unknown");
    }

    private void SetFollow(Entity<VerityComponent> ent)
    {
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        // staying is following the spot she is on
        var target = !ent.Comp.Staying && ent.Comp.Friend is { } owner && Exists(owner)
            ? new EntityCoordinates(owner, 0, 0)
            : Transform(ent).Coordinates;

        _npc.SetBlackboard(ent, NPCBlackboard.FollowTarget, target, htn);
    }
}
