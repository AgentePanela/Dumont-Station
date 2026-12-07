using Content.Server.Radio;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.NanoChat;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Speech;
using Robust.Shared.Player;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private SharedNanoChatSystem _nanoChatShared = default!;

    // only keeps radio newest lines between two thoughts
    private readonly int _maxHeard = 20;

    private void InitializePerception()
    {
        SubscribeLocalEvent<VerityComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<VerityComponent, RadioReceiveEvent>(OnRadio);
        SubscribeLocalEvent<VerityComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<NanoChatMessageReceivedEvent>(OnNanoChat);
    }

    private void OnListen(Entity<VerityComponent> ent, ref ListenEvent args)
    {
        if (args.Source == ent.Owner)
            return;

        Hear(ent.Owner, Loc.GetString("verity-heard-local",
            ("name", Identity.Name(args.Source, EntityManager)), ("message", args.Message)), true);
    }

    private void OnRadio(Entity<VerityComponent> ent, ref RadioReceiveEvent args)
    {
        if (args.MessageSource == ent.Owner)
            return;

        if (!TryGetVerityMind(ent, out var mind))
            return;

        var message = args.OriginalChatMsg.Message;
        var addressed = args.MessageSource == mind.Comp.Friend
                        || message.Contains("verity", StringComparison.OrdinalIgnoreCase);

        Hear(ent.Owner, Loc.GetString("verity-heard-radio", ("channel", args.Channel.LocalizedName),
            ("name", Identity.Name(args.MessageSource, EntityManager)), ("message", message)), addressed);
    }

    private void OnPickedUp(Entity<VerityComponent> ent, ref GotEquippedHandEvent args)
    {
        // shortcut: until the box exists (stage 3), the first one to pick Verity up becomes the owner
        if (!TryGetVerityMind(ent, out var mind)
            || mind.Comp.Friend is { } owner && Exists(owner) && !_mobState.IsDead(owner) && HasComp<ActorComponent>(owner))
            return;

        mind.Comp.Friend = args.User;
        ent.Comp.Staying = false;
        SetFollow(ent, mind.Comp);
        Hear(ent.Owner, Loc.GetString("verity-heard-new-owner", ("name", Identity.Name(args.User, EntityManager))), true);
    }

    private void OnNanoChat(ref NanoChatMessageReceivedEvent args)
    {
        if (!TryComp<VerityComponent>(args.CardUid, out var verity) || !TryComp<NanoChatCardComponent>(args.CardUid, out var card))
            return;

        var read = verity.NanoChatRead;
        foreach (var (number, messages) in _nanoChatShared.GetMessages((args.CardUid, card)))
        {
            foreach (var message in messages)
            {
                if (message.Timestamp <= verity.NanoChatRead || message.SenderId == card.Number)
                    continue;

                var name = _nanoChatShared.GetRecipient((args.CardUid, card), number)?.Name
                           ?? Loc.GetString("verity-unknown-sender");
                Hear(args.CardUid, Loc.GetString("verity-heard-nanozap",
                    ("name", name), ("number", number.ToString("D4")), ("message", message.Content)), true);
                verity.LastNanoChatSender = number;
                if (message.Timestamp > read)
                    read = message.Timestamp;
            }
        }

        verity.NanoChatRead = read;
    }

    private void Hear(EntityUid body, string line, bool addressed)
    {
        if (!TryGetVerityMind(body, out var mind))
            return;

        mind.Comp.Heard.Add(line);
        if (mind.Comp.Heard.Count > _maxHeard)
            mind.Comp.Heard.RemoveAt(0);

        mind.Comp.Addressed |= addressed;
    }
}
