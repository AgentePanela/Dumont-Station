using Content.Server.Polymorph.Systems;
using Content.Shared._Dumont.Verity;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.NPC.Systems;
using Content.Shared.Polymorph;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private SharedStunSystem _stun = default!;

    private static readonly ProtoId<PolymorphPrototype> MonsterPolymorph = "VerityMonster";
    private static readonly ProtoId<PolymorphPrototype> DemonPolymorph = "VerityDemon";

    // the window to cage or exorcise it after it comes back
    private static readonly TimeSpan RevertStun = TimeSpan.FromSeconds(10);

    private void InitializePhases()
    {
        SubscribeLocalEvent<VerityComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<VerityComponent, GetMeleeDamageEvent>(OnGetMeleeDamage);
    }

    private void UpdatePhase(Entity<VerityComponent> body, VerityMindComponent mind, float frameTime)
    {
        if (body.Comp.StunnedUntil is { } until && _timing.CurTime >= until)
        {
            body.Comp.StunnedUntil = null;
            UpdateVisuals(body, mind);
        }

        if (IsMonsterPhase(mind.Phase))
            return;

        mind.Mood = Math.Max(0f, mind.Mood - body.Comp.MoodDecay * frameTime / 60f);

        var elapsed = _timing.CurTime - mind.CycleStart;
        if (mind.Mood <= 0f || elapsed >= body.Comp.MonsterAfter)
            SetPhase(body, mind, VerityPhase.Monster);
        else if (mind.Phase == VerityPhase.Assistant && (mind.Mood < body.Comp.GlitchMood || elapsed >= body.Comp.GlitchAfter))
            SetPhase(body, mind, VerityPhase.Glitch);
    }

    private static bool IsMonsterPhase(VerityPhase phase) => phase is VerityPhase.Monster or VerityPhase.Demon;

    private void ChangeMood(Entity<VerityComponent> body, VerityMindComponent mind, int delta)
    {
        var step = body.Comp.MoodStep;
        mind.Mood = Math.Clamp(mind.Mood + Math.Clamp(delta, -step, step), 0f, 100f);
    }

    public bool TrySetMood(EntityUid body, float mood)
    {
        if (!TryGetVerityMind(body, out var mind))
            return false;

        mind.Comp.Mood = Math.Clamp(mood, 0f, 100f);
        return true;
    }

    public bool TrySetPhase(EntityUid body, VerityPhase phase)
    {
        if (!TryComp<VerityComponent>(body, out var comp) || !TryGetVerityMind(body, out var mind))
            return false;

        // otherwise the low mood or the old cycle glitches it again on the next tick
        if (phase == VerityPhase.Assistant)
        {
            mind.Comp.Mood = 100f;
            mind.Comp.CycleStart = _timing.CurTime;
        }

        SetPhase((body, comp), mind.Comp, phase);
        return true;
    }

    private void SetPhase(Entity<VerityComponent> body, VerityMindComponent mind, VerityPhase phase)
    {
        var old = mind.Phase;
        if (old == phase || old == VerityPhase.Demon)
            return;

        if (phase == VerityPhase.Monster && !IsMonsterPhase(old) && mind.Transformations + 1 >= mind.TransformLimit)
            phase = VerityPhase.Demon; // monster transform limit before become a monster forever

        Log.Info($"Verity {ToPrettyString(body)} went from {old} to {phase} with mood {mind.Mood:F0}");
        mind.Phase = phase;

        if (IsMonsterPhase(phase))
        {
            if (old != VerityPhase.Monster) // monster > demon
                mind.Transformations++;

            if (_polymorph.PolymorphEntity(body, phase == VerityPhase.Demon ? DemonPolymorph : MonsterPolymorph) == null)
            {
                Log.Warning($"Verity {ToPrettyString(body)} could not turn into {phase}");
                mind.Phase = old;
                if (old != VerityPhase.Monster)
                    mind.Transformations--;
            }

            return;
        }

        if (IsMonsterPhase(old))
        {
            _polymorph.Revert(body.Owner);
            return;
        }

        RefreshActions(body, mind);
        UpdateVisuals(body, mind);
    }

    // The mind already moved with the polymorph!
    private void OnPolymorphed(Entity<VerityComponent> ent, ref PolymorphedEvent args)
    {
        if (args.NewEntity != ent.Owner || !TryGetVerityMind(ent, out var mind))
            return;

        if (args.IsRevert)
        {
            mind.Comp.Phase = VerityPhase.Glitch;
            mind.Comp.Mood = ent.Comp.RevertMood;
            mind.Comp.CycleStart = _timing.CurTime;
            ent.Comp.Staying = false;
            ent.Comp.Hunting = null;
            _stun.TryUpdateParalyzeDuration(ent, RevertStun);
            ent.Comp.StunnedUntil = _timing.CurTime + RevertStun;
        }
        else if (mind.Comp.Friend is { } owner)
        {
            _faction.IgnoreEntity(ent.Owner, owner);
        }

        RefreshActions(ent, mind.Comp);
        UpdateVisuals(ent, mind.Comp);
        SetFollow(ent, mind.Comp);
    }

    private void OnGetMeleeDamage(Entity<VerityComponent> ent, ref GetMeleeDamageEvent args)
    {
        if (!TryGetVerityMind(ent, out var mind))
            return;

        args.Damage *= 1f + ent.Comp.DangerPerTransformation * Math.Max(0, mind.Comp.Transformations - 1);
    }

    private void UpdateVisuals(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        var state = body.Comp.StunnedUntil != null ? VerityVisualState.Stunned
            : mind.Phase == VerityPhase.Assistant ? VerityVisualState.Happy
            : VerityVisualState.Glitch;

        _appearance.SetData(body, VerityVisuals.State, state);
    }

    private void SetTyping(EntityUid uid, bool typing)
    {
        _appearance.SetData(uid, TypingIndicatorVisuals.State, typing ? TypingIndicatorState.Typing : TypingIndicatorState.None);
    }
}
