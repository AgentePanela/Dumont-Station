using Content.Shared.Actions;

namespace Content.Shared._Dumont.Verity;

public sealed partial class VerityOpenDoorActionEvent : EntityTargetActionEvent;

public sealed partial class VerityBoltDoorActionEvent : EntityTargetActionEvent;

public sealed partial class VerityFlickerActionEvent : EntityTargetActionEvent;

public sealed partial class VerityBreakLightActionEvent : EntityTargetActionEvent;

public sealed partial class VerityToggleActionEvent : EntityTargetActionEvent;

public sealed partial class VerityMimicActionEvent : EntityTargetActionEvent;

public sealed partial class VerityVanishActionEvent : InstantActionEvent;
