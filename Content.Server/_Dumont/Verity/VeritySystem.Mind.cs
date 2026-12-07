using Content.Shared.Mind;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private SharedMindSystem _mind = default!;

    private bool TryGetVerityMind(EntityUid body, out Entity<VerityMindComponent> mind)
    {
        mind = default;
        if (!_mind.TryGetMind(body, out var mindId, out _) || !TryComp<VerityMindComponent>(mindId, out var comp))
            return false;

        mind = (mindId, comp);
        return true;
    }

    private bool TryEnsureVerityMind(Entity<VerityComponent> body, out Entity<VerityMindComponent> mind)
    {
        if (TryGetVerityMind(body, out mind))
            return true;

        // someone else mind (a player?), who took it over
        if (_mind.TryGetMind(body, out _, out _))
            return false;

        var created = _mind.CreateMind(null, Name(body));
        var comp = EnsureComp<VerityMindComponent>(created);
        comp.TransformLimit = _random.Next(body.Comp.MinTransformLimit, body.Comp.MaxTransformLimit + 1);
        comp.CycleStart = _timing.CurTime;
        _mind.TransferTo(created, body, mind: created.Comp);

        mind = (created, comp);
        RefreshActions(body, comp);
        UpdateVisuals(body, comp);
        SetFollow(body, comp);
        return true;
    }
}
