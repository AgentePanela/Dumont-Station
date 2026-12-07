using System.Linq;
using System.Text;
using Content.Goobstation.Shared.Teleportation.Systems;
using Content.Server.Ghost;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.NPC.HTN;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Speech.Components;
using Content.Server.SurveillanceCamera;
using Content.Shared._Dumont.Verity;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Destructible.Thresholds;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private ApcSystem _apc = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private PoweredLightSystem _light = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedRandomTeleportSystem _teleport = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SurveillanceCameraSystem _camera = default!;

    private static readonly MinMax VanishRadius = new(5, 12);

    private const string FollowOrder = "follow";
    private const string StayOrder = "stay";
    private const string HuntOrder = "hunt";

    private void InitializeAbilities()
    {
        SubscribeLocalEvent<VerityComponent, VerityOpenDoorActionEvent>(OnOpenDoor);
        SubscribeLocalEvent<VerityComponent, VerityBoltDoorActionEvent>(OnBoltDoor);
        SubscribeLocalEvent<VerityComponent, VerityFlickerActionEvent>(OnFlicker);
        SubscribeLocalEvent<VerityComponent, VerityBreakLightActionEvent>(OnBreakLight);
        SubscribeLocalEvent<VerityComponent, VerityToggleActionEvent>(OnToggle);
        SubscribeLocalEvent<VerityComponent, VerityMimicActionEvent>(OnMimic);
        SubscribeLocalEvent<VerityComponent, VerityVanishActionEvent>(OnVanish);
    }

    #region Actions

    private void OnOpenDoor(Entity<VerityComponent> ent, ref VerityOpenDoorActionEvent args)
    {
        if (args.Handled || !TryComp<DoorComponent>(args.Target, out var door) || !TryGetVerityMind(ent, out var mind))
            return;

        if (mind.Comp.Phase == VerityPhase.Assistant)
        {
            // the helper only opens what the owner could
            if (mind.Comp.Friend is { } owner && _door.TryOpen(args.Target, door, owner))
                args.Handled = true;
            else
                ent.Comp.Refusal = Loc.GetString("verity-refused-access");
            return;
        }

        if (TryComp<DoorBoltComponent>(args.Target, out var bolt) && bolt.BoltsDown)
            RaiseLocalEvent(args.Target, new StationAiBoltEvent { Bolted = false, User = ent });

        if (door.State == DoorState.Welded || bolt is { BoltsDown: true })
        {
            ent.Comp.Refusal = Loc.GetString("verity-refused-nothing");
            return;
        }

        _door.StartOpening(args.Target, door, ent);
        args.Handled = true;
    }

    private void OnBoltDoor(Entity<VerityComponent> ent, ref VerityBoltDoorActionEvent args)
    {
        if (args.Handled || !TryComp<DoorBoltComponent>(args.Target, out var bolt))
            return;

        var wanted = !bolt.BoltsDown;
        RaiseLocalEvent(args.Target, new StationAiBoltEvent { Bolted = wanted, User = ent });

        if (bolt.BoltsDown == wanted)
            args.Handled = true;
        else
            ent.Comp.Refusal = Loc.GetString("verity-refused-nothing");
    }

    private void OnFlicker(Entity<VerityComponent> ent, ref VerityFlickerActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = _ghost.DoGhostBooEvent(args.Target);
        if (!args.Handled)
            ent.Comp.Refusal = Loc.GetString("verity-refused-nothing");
    }

    private void OnBreakLight(Entity<VerityComponent> ent, ref VerityBreakLightActionEvent args)
    {
        if (args.Handled || !TryComp<PoweredLightComponent>(args.Target, out var light))
            return;

        args.Handled = _light.TryDestroyBulb(args.Target, light);
        if (!args.Handled)
            ent.Comp.Refusal = Loc.GetString("verity-refused-nothing");
    }

    private void OnToggle(Entity<VerityComponent> ent, ref VerityToggleActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<SurveillanceCameraComponent>(args.Target, out var camera))
            _camera.SetActive(args.Target, !camera.Active, camera);
        else if (TryComp<ApcComponent>(args.Target, out var apc))
            _apc.ApcToggleBreaker(args.Target, apc);
        else
            _power.TogglePower(args.Target, user: ent);

        args.Handled = true;
    }

    private void OnMimic(Entity<VerityComponent> ent, ref VerityMimicActionEvent args)
    {
        if (args.Handled)
            return;

        // speaks with the victim name until it picks another
        EnsureComp<VoiceOverrideComponent>(ent).NameOverride = Identity.Name(args.Target, EntityManager);
        args.Handled = true;
    }

    private void OnVanish(Entity<VerityComponent> ent, ref VerityVanishActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = _teleport.RandomTeleport(ent, VanishRadius) != null;
        if (!args.Handled)
            ent.Comp.Refusal = Loc.GetString("verity-refused-nothing");
    }

    #endregion

    /// <summary>
    /// Gives the body the actions its phase allows and takes the rest away.
    /// </summary>
    private void RefreshActions(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        foreach (var entry in body.Comp.Actions)
        {
            var existing = FindAction(body, entry.Action);
            var allowed = entry.Phases.Contains(mind.Phase);

            if (allowed && existing == null)
                _actions.AddAction(body, entry.Action);
            else if (!allowed && existing is { } action)
                _actions.RemoveAction(body.Owner, action.Owner);
        }
    }

    // also finds actions another component gave, like the shadowling veil
    private Entity<ActionComponent>? FindAction(EntityUid body, EntProtoId proto)
    {
        foreach (var action in _actions.GetActions(body))
        {
            if (Prototype(action)?.ID == proto.Id)
                return action;
        }

        return null;
    }

    private IEnumerable<string> AvailableActions(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        if (IsMonsterPhase(mind.Phase))
            yield return HuntOrder;
        else if (HasComp<HTNComponent>(body))
        {
            yield return FollowOrder;
            yield return StayOrder;
        }

        foreach (var entry in body.Comp.Actions)
        {
            if (entry.Phases.Contains(mind.Phase))
                yield return entry.Name;
        }
    }

    private string AvailableActionNames(Entity<VerityComponent> body, VerityMindComponent mind)
    {
        return string.Join(" | ", AvailableActions(body, mind).Select(a => $"\"{a}\""));
    }

    private string? UseAction(Entity<VerityComponent> body, VerityMindComponent mind, string name, int? number)
    {
        if (!AvailableActions(body, mind).Contains(name))
            return Loc.GetString("verity-refused-phase");

        var target = number is { } n && n >= 1 && n <= body.Comp.Things.Count ? body.Comp.Things[n - 1] : (EntityUid?) null;

        switch (name)
        {
            case FollowOrder:
            case StayOrder:
                body.Comp.Staying = name == StayOrder;
                SetFollow(body, mind);
                return null;
            case HuntOrder:
                if (target is not { } prey || !HasComp<ActorComponent>(prey) || prey == mind.Friend)
                    return Loc.GetString("verity-refused-object");

                body.Comp.Hunting = prey;
                _faction.AggroEntity(body.Owner, prey);
                SetFollow(body, mind);
                return null;
        }

        var entry = body.Comp.Actions.First(e => e.Name == name);
        if (FindAction(body, entry.Action) is not { } action)
            return Loc.GetString("verity-refused-phase");

        if (!_actions.ValidAction(action))
            return Loc.GetString("verity-refused-cooldown");

        if (TryComp<EntityTargetActionComponent>(action, out var targeted))
        {
            if (target is not { } thing || !_actions.ValidateEntityTarget(body, thing, (action, targeted)))
                return Loc.GetString("verity-refused-object");

            _actions.SetEventTarget(action, thing);
        }

        body.Comp.Refusal = null;
        _actions.PerformAction(body.Owner, action, predicted: false);
        return _actions.GetEvent(action) is { Handled: true }
            ? null
            : body.Comp.Refusal ?? Loc.GetString("verity-refused-nothing");
    }

    /// <summary>
    /// Lists what is around for the LLM.
    /// </summary>
    private void DescribeThings(Entity<VerityComponent> body, VerityMindComponent mind, StringBuilder context)
    {
        var coords = Transform(body).Coordinates;
        var found = new HashSet<EntityUid>();

        if (IsMonsterPhase(mind.Phase))
        {
            foreach (var person in Nearby(body))
            {
                if (person != mind.Friend)
                    found.Add(person);
            }
        }
        else
        {
            foreach (var door in _lookup.GetEntitiesInRange<DoorComponent>(coords, body.Comp.SeeRange))
                found.Add(door);
            foreach (var light in _lookup.GetEntitiesInRange<PoweredLightComponent>(coords, body.Comp.SeeRange))
                found.Add(light);
            foreach (var machine in _lookup.GetEntitiesInRange<ApcPowerReceiverComponent>(coords, body.Comp.SeeRange))
                found.Add(machine);
            foreach (var apc in _lookup.GetEntitiesInRange<ApcComponent>(coords, body.Comp.SeeRange))
                found.Add(apc);
        }

        body.Comp.Things = found
            .OrderBy(uid => (_transform.GetWorldPosition(uid) - _transform.GetWorldPosition(body)).LengthSquared())
            .Take(body.Comp.MaxThings)
            .ToList();

        if (body.Comp.Things.Count == 0)
            return;

        context.AppendLine();
        context.AppendLine(Loc.GetString("verity-context-things"));
        for (var i = 0; i < body.Comp.Things.Count; i++)
        {
            var uid = body.Comp.Things[i];
            context.AppendLine(Loc.GetString($"verity-thing-{ThingKind(uid)}", ("number", i + 1), ("name", ThingName(uid)),
                ("bolted", TryComp<DoorBoltComponent>(uid, out var bolt) && bolt.BoltsDown ? "true" : "false")));
        }
    }

    private string ThingName(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid) ? Describe(uid) : Name(uid);
    }

    private string ThingKind(EntityUid uid)
    {
        if (HasComp<ActorComponent>(uid))
            return "person";
        if (HasComp<DoorComponent>(uid))
            return "door";
        if (HasComp<PoweredLightComponent>(uid))
            return "light";
        if (HasComp<SurveillanceCameraComponent>(uid))
            return "camera";
        if (HasComp<ApcComponent>(uid))
            return "apc";
        return "machine";
    }
}
