using Content.Server._DV.CartridgeLoader.Cartridges;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._DV.NanoChat;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.Server._Dumont.Verity;

public sealed partial class VeritySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private NanoChatCartridgeSystem _nanoChat = default!;
    [Dependency] private RadioSystem _radio = default!;

    private static readonly ProtoId<RadioChannelPrototype> CommonChannel = "Common";

    private void Execute(Entity<VerityComponent> ent, VerityReply reply)
    {
        if (reply.Reason != null)
            Log.Debug($"Verity {ToPrettyString(ent)}: {reply.Reason}");

        switch (reply.Action)
        {
            case VerityAction.Follow:
                ent.Comp.Staying = false;
                SetFollow(ent);
                break;
            case VerityAction.Stay:
                ent.Comp.Staying = true;
                SetFollow(ent);
                break;
        }

        if (reply.Say is { } say)
            Say(ent, say, reply.Channel, reply.Target);
    }

    private void Say(Entity<VerityComponent> ent, string text, VerityChannel channel, string? target)
    {
        if (channel == VerityChannel.NanoChat && SendFromNanoChat(ent, text, target) is { } number)
        {
            Remember(ent.Comp, [Loc.GetString("verity-said-nanozap", ("number", number.ToString("D4")), ("message", text))]);
            return;
        }

        if (channel == VerityChannel.Radio)
        {
            _radio.SendRadioMessage(ent, text, CommonChannel, ent);
            Remember(ent.Comp, [Loc.GetString("verity-said-radio", ("message", text))]);
            return;
        }

        // local, and the fallback when nanozap has nobody to write to
        _chat.TrySendInGameICMessage(ent, text, InGameICChatType.Speak, ChatTransmitRange.Normal,
            checkRadioPrefix: false, ignoreActionBlocker: true);
        Remember(ent.Comp, [Loc.GetString("verity-said-local", ("message", text))]);
    }

    private uint? SendFromNanoChat(Entity<VerityComponent> ent, string text, string? target)
    {
        if (!TryComp<NanoChatCardComponent>(ent, out var card))
            return null;

        uint? number = uint.TryParse(target?.TrimStart('#'), out var parsed) ? parsed : OwnerNumber(ent);
        if (number is not { } to)
            return null;

        _nanoChat.SendFromCard((ent, card), to, text);
        return to;
    }

    private uint? OwnerNumber(Entity<VerityComponent> ent)
    {
        if (ent.Comp.Friend is not { } owner || !_idCard.TryFindIdCard(owner, out var id))
            return null;

        return CompOrNull<NanoChatCardComponent>(id)?.Number;
    }
}
