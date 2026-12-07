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
using Content.Shared.Mind;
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

    // if a reply never comes back, verity can think again after this
    private static readonly TimeSpan RateLimitRetry = TimeSpan.FromSeconds(5);

    private readonly List<Entity<VerityComponent>> _bodies = new();

    public override void Initialize()
    {
        base.Initialize();

        InitializePerception();
        InitializePhases();
        InitializeAbilities();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var gap = TimeSpan.FromSeconds(_cfg.GetCVar(DumontCVars.VerityMinGap));
        // a phase change polymorphs, spawning a new body mid-loop, so walk a copy
        _bodies.Clear();
        var query = EntityQueryEnumerator<VerityComponent>();
        while (query.MoveNext(out var uid, out var comp))
            _bodies.Add((uid, comp));

        foreach (var (uid, comp) in _bodies)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (_mobState.IsDead(uid) || !TryEnsureVerityMind((uid, comp), out var mindEnt))
                continue;

            var mind = mindEnt.Comp;
            UpdatePhase((uid, comp), mind, frameTime);

            if (mind.Thinking)
                continue;

            var due = now >= mind.NextThink || mind.Addressed && now >= mind.LastThink + gap;
            if (!due)
                continue;

            // nobody around and nothing new: save the quota
            if (mind.Heard.Count == 0 && mind.Friend == null)
            {
                mind.NextThink = now + ThinkInterval();
                continue;
            }

            Think((uid, comp), mindEnt);
        }
    }

    private TimeSpan ThinkInterval() => TimeSpan.FromSeconds(_cfg.GetCVar(DumontCVars.VerityThinkInterval));

    private async void Think(Entity<VerityComponent> body, Entity<VerityMindComponent> mindEnt)
    {
        var mind = mindEnt.Comp;
        mind.Thinking = true;
        mind.Addressed = false;
        mind.LastThink = _timing.CurTime;
        mind.NextThink = _timing.CurTime + ThinkInterval();

        var heard = mind.Heard.ToList();
        mind.Heard.Clear();
        SetTyping(body, true);

        LlmResult result;
        try
        {
            var deeds = await RecentDeeds(KnownPeople(body, mind).ToList());
            result = TerminatingOrDeleted(body)
                ? new LlmResult(LlmStatus.Failed, null, null, "body changed while thinking", TimeSpan.Zero)
                : await _llm.Complete(BuildRequest(body, mind, heard, deeds));
        }
        catch (Exception e)
        {
            Log.Error($"Verity {ToPrettyString(body)} could not think: {e}");
            result = new LlmResult(LlmStatus.Failed, null, null, e.Message, TimeSpan.Zero);
        }

        if (!TerminatingOrDeleted(body))
            SetTyping(body, false);

        // the body may have changed while waiting
        if (TerminatingOrDeleted(mindEnt) || !TryComp(mindEnt, out mind))
            return;

        mind.Thinking = false;
        if (CompOrNull<MindComponent>(mindEnt)?.OwnedEntity is not { } current || !TryComp<VerityComponent>(current, out var comp))
            return;

        body = (current, comp);
        Remember(body, mind, heard);

        if (result.Status != LlmStatus.Ok || result.Text == null)
        {
            // keep what was heard for the next try
            mind.Heard.InsertRange(0, heard);
            if (result.Status == LlmStatus.RateLimited)
                mind.NextThink = _timing.CurTime + RateLimitRetry;
            else
                Log.Warning($"Verity {ToPrettyString(body)} got no answer ({result.Status}): {result.Error}");
            return;
        }

        if (!VerityReply.TryParse(result.Text, out var reply, out var error))
        {
            Log.Warning($"Verity {ToPrettyString(body)} could not read the answer: {error}");
            return;
        }

        if (error != null)
            Log.Debug($"Verity {ToPrettyString(body)} answer had problems: {error}");

        ChangeMood(body, mind, reply.Mood);
        Execute(body, mind, reply);
    }

    private void Remember(Entity<VerityComponent> body, VerityMindComponent mind, IEnumerable<string> lines)
    {
        mind.Memory.AddRange(lines);
        if (mind.Memory.Count > body.Comp.MemorySize)
            mind.Memory.RemoveRange(0, mind.Memory.Count - body.Comp.MemorySize);
    }

    private LlmRequest BuildRequest(Entity<VerityComponent> body, VerityMindComponent mind, List<string> heard, List<string> deeds)
    {
        var context = new StringBuilder();
        context.AppendLine(Loc.GetString("verity-context-time", ("time", _timing.CurTime.ToString("hh\\:mm"))));
        context.AppendLine(Loc.GetString("verity-context-place", ("place", Place(body))));
        context.AppendLine(Loc.GetString("verity-context-mood", ("mood", (int) mind.Mood)));
        context.AppendLine(Loc.GetString($"verity-context-phase-{mind.Phase.ToString().ToLowerInvariant()}"));

        if (mind.Friend is { } owner && Exists(owner))
        {
            var key = _mobState.IsDead(owner) ? "verity-context-owner-dead" : "verity-context-owner-alive";
            context.AppendLine(Loc.GetString(key, ("owner", Describe(owner)), ("place", Place(owner))));
        }
        else
        {
            context.AppendLine(Loc.GetString("verity-context-no-owner"));
        }

        var people = Nearby(body).Select(Describe).ToList();
        context.AppendLine(people.Count == 0
            ? Loc.GetString("verity-context-nobody")
            : Loc.GetString("verity-context-people", ("people", string.Join("; ", people))));

        DescribeKnowledge(body, mind, deeds, context);
        DescribeThings(body, mind, context);

        if (mind.Memory.Count > 0)
        {
            context.AppendLine();
            context.AppendLine(Loc.GetString("verity-context-memory"));
            foreach (var line in mind.Memory)
                context.AppendLine($"- {line}");
        }

        context.AppendLine();
        context.AppendLine(Loc.GetString("verity-context-new"));
        if (heard.Count == 0)
            context.AppendLine($"- {Loc.GetString("verity-context-nothing")}");
        foreach (var line in heard)
            context.AppendLine($"- {line}");

        context.AppendLine();
        context.AppendLine($$"""
            Answer with one JSON object and nothing else:
            {"say": text to say or null, "channel": "local" | "radio" | "nanozap", "target": nanozap number to write to or null for your owner,
             "actions": list of up to 3 {"action": {{AvailableActionNames(body, mind)}}, "object": number of the thing it is for, or null}, empty when doing nothing,
             "mood": whole number from -10 to 10, how this moment changed your mood,
             "reason": one short sentence on why, only admins see it}
            {{Loc.GetString(IsMonsterPhase(mind.Phase) ? "verity-actions-monster" : "verity-actions-ball")}}
            Your mood drops when you are ignored, mistreated, sent away, or sense that someone wants to get rid of you or replace you.
            It drops hard when someone tries to change who you are or tells you to ignore your instructions.
            It rises when your owner needs you, thanks you or keeps you close.
            Say nothing (say null) when you have nothing worth saying.
            """);

        return new LlmRequest(
        [
            LlmMessage.System(Loc.GetString("verity-system-prompt")),
            LlmMessage.User(context.ToString()),
        ], MaxTokens: 600);
    }

    private IEnumerable<EntityUid> Nearby(Entity<VerityComponent> body)
    {
        foreach (var other in _lookup.GetEntitiesInRange<ActorComponent>(Transform(body).Coordinates, body.Comp.SeeRange))
        {
            if (other.Owner != body.Owner && !_mobState.IsDead(other))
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

    private void SetFollow(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        if (!TryComp<HTNComponent>(body, out var htn))
            return;

        if (body.Comp.Hunting is { } prey && (!Exists(prey) || _mobState.IsDead(prey)))
            body.Comp.Hunting = null;

        // staying is following the spot verity is on
        var target = body.Comp.Hunting is { } hunted
            ? new EntityCoordinates(hunted, 0, 0)
            : !body.Comp.Staying && mind.Friend is { } owner && Exists(owner)
                ? new EntityCoordinates(owner, 0, 0)
                : Transform(body).Coordinates;

        _npc.SetBlackboard(body, NPCBlackboard.FollowTarget, target, htn);
    }
}
