using Robust.Shared.Serialization;

namespace Content.Shared._Dumont.Verity;

[Serializable, NetSerializable]
public enum VerityVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VerityVisualState : byte
{
    Happy,
    Glitch,
    Stunned,
}
