using Content.Server.Radio;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.NanoChat;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Speech;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private SharedNanoChatSystem _nanoChatShared = default!;

    // only keeps radio newest lines between two thoughts
    private readonly int _maxHeard = 20;

    private void InitializePerception()
    {
        SubscribeLocalEvent<VerityComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VerityComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<VerityComponent, RadioReceiveEvent>(OnRadio);
        SubscribeLocalEvent<VerityComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<NanoChatMessageReceivedEvent>(OnNanoChat);
    }

    private void OnMapInit(Entity<VerityComponent> ent, ref MapInitEvent args)
    {
        SetFollow(ent);
    }

    private void OnListen(Entity<VerityComponent> ent, ref ListenEvent args)
    {
        if (args.Source == ent.Owner)
            return;

        Hear(ent, Loc.GetString("verity-heard-local",
            ("name", Identity.Name(args.Source, EntityManager)), ("message", args.Message)), true);
    }

    private void OnRadio(Entity<VerityComponent> ent, ref RadioReceiveEvent args)
    {
        if (args.MessageSource == ent.Owner)
            return;

        var message = args.OriginalChatMsg.Message;
        var addressed = args.MessageSource == ent.Comp.Friend
                        || message.Contains("verity", StringComparison.OrdinalIgnoreCase);

        Hear(ent, Loc.GetString("verity-heard-radio", ("channel", args.Channel.LocalizedName),
            ("name", Identity.Name(args.MessageSource, EntityManager)), ("message", message)), addressed);
    }

    private void OnPickedUp(Entity<VerityComponent> ent, ref GotEquippedHandEvent args)
    {
        // shortcut: until her box exists (stage 3), the first one to pick her up becomes the owner
        if (ent.Comp.Friend is { } owner && Exists(owner) && !_mobState.IsDead(owner))
            return;

        ent.Comp.Friend = args.User;
        ent.Comp.Staying = false;
        SetFollow(ent);
        Hear(ent, Loc.GetString("verity-heard-new-owner", ("name", Identity.Name(args.User, EntityManager))), true);
    }

    private void OnNanoChat(ref NanoChatMessageReceivedEvent args)
    {
        if (!TryComp<VerityComponent>(args.CardUid, out var verity) || !TryComp<NanoChatCardComponent>(args.CardUid, out var card))
            return;

        var ent = new Entity<VerityComponent>(args.CardUid, verity);
        var read = verity.NanoChatRead;
        foreach (var (number, messages) in _nanoChatShared.GetMessages((args.CardUid, card)))
        {
            foreach (var message in messages)
            {
                if (message.Timestamp <= verity.NanoChatRead || message.SenderId == card.Number)
                    continue;

                var name = _nanoChatShared.GetRecipient((args.CardUid, card), number)?.Name
                           ?? Loc.GetString("verity-unknown-sender");
                Hear(ent, Loc.GetString("verity-heard-nanozap",
                    ("name", name), ("number", number.ToString("D4")), ("message", message.Content)), true);
                verity.LastNanoChatSender = number;
                if (message.Timestamp > read)
                    read = message.Timestamp;
            }
        }

        verity.NanoChatRead = read;
    }

    private void Hear(Entity<VerityComponent> ent, string line, bool addressed)
    {
        ent.Comp.Heard.Add(line);
        if (ent.Comp.Heard.Count > _maxHeard)
            ent.Comp.Heard.RemoveAt(0);

        ent.Comp.Addressed |= addressed;
    }
}
