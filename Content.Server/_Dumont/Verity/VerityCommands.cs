using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Dumont.Verity;

[AdminCommand(AdminFlags.Fun)]
public sealed partial class VerityMoodCommand : LocalizedEntityCommands
{
    [Dependency] private VeritySystem _verity = default!;

    public override string Command => "veritymood";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !float.TryParse(args[1], out var mood))
        {
            shell.WriteError(Help);
            return;
        }

        if (VerityCommandHelper.Find(shell, EntityManager, args[0]) is { } body && !_verity.TrySetMood(body, mood))
            shell.WriteError(Loc.GetString("cmd-verity-not-found"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.Components<VerityComponent>(args[0]), "<entity>")
            : CompletionResult.FromHint("<0-100>");
    }
}

[AdminCommand(AdminFlags.Fun)]
public sealed partial class VerityPhaseCommand : LocalizedEntityCommands
{
    [Dependency] private VeritySystem _verity = default!;

    public override string Command => "verityphase";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !Enum.TryParse<VerityPhase>(args[1], true, out var phase))
        {
            shell.WriteError(Help);
            return;
        }

        if (VerityCommandHelper.Find(shell, EntityManager, args[0]) is { } body && !_verity.TrySetPhase(body, phase))
            shell.WriteError(Loc.GetString("cmd-verity-not-found"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.Components<VerityComponent>(args[0]), "<entity>")
            : CompletionResult.FromHintOptions(["assistant", "glitch", "monster", "demon"], "<phase>");
    }
}

internal static class VerityCommandHelper
{
    public static EntityUid? Find(IConsoleShell shell, IEntityManager entMan, string arg)
    {
        if (NetEntity.TryParse(arg, out var net)
            && entMan.TryGetEntity(net, out var uid)
            && entMan.HasComponent<VerityComponent>(uid))
            return uid;

        shell.WriteError(Loc.GetString("cmd-verity-not-found"));
        return null;
    }
}
