namespace Content.Server._Dumont.Verity;

/// <summary>
/// It's me, It's Verity.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VerityComponent : Component
{
    /// <summary>
    /// The one person they is attached to.
    /// </summary>
    [ViewVariables]
    public EntityUid? Friend;

    /// <summary>
    /// What they heard or saw since the last time they thought, oldest first.
    /// </summary>
    [ViewVariables]
    public List<string> Heard = new();

    [ViewVariables]
    public List<string> Memory = new();

    [DataField]
    public int MemorySize = 30;

    [DataField, AutoPausedField]
    public TimeSpan NextThink;

    [DataField, AutoPausedField]
    public TimeSpan LastThink;

    /// <summary>
    /// Someone talked to they
    /// </summary>
    [ViewVariables]
    public bool Addressed;

    /// <summary>
    /// Waiting the LLM response.
    /// </summary>
    [ViewVariables]
    public bool Thinking;

    [ViewVariables]
    public uint? LastNanoChatSender;

    /// <summary>
    /// Newest NanoZap message read
    /// </summary>
    [ViewVariables]
    public TimeSpan NanoChatRead;

    /// <summary>
    /// Stopped following because was told to stay
    /// </summary>
    [ViewVariables]
    public bool Staying;

    [DataField]
    public float SeeRange = 7f;
}
