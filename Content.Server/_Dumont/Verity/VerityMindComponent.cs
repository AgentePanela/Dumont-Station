namespace Content.Server._Dumont.Verity;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VerityMindComponent : Component
{
    /// <summary>
    /// The person Verity is attached to.
    /// </summary>
    [ViewVariables]
    public EntityUid? Friend;

    /// <summary>
    /// What was heard or seen since the last thought, oldest first.
    /// </summary>
    [ViewVariables]
    public List<string> Heard = new();

    [ViewVariables]
    public List<string> Memory = new();

    [DataField, AutoPausedField]
    public TimeSpan NextThink;

    [DataField, AutoPausedField]
    public TimeSpan LastThink;

    /// <summary>
    /// Someone talked to Verity.
    /// </summary>
    [ViewVariables]
    public bool Addressed;

    /// <summary>
    /// Waiting for the LLM.
    /// </summary>
    [ViewVariables]
    public bool Thinking;

    /// <summary>
    /// 100 is happy, 0 turns Verity into the monster.
    /// </summary>
    [ViewVariables]
    public float Mood = 100f;

    [ViewVariables]
    public VerityPhase Phase = VerityPhase.Assistant;

    [DataField, AutoPausedField]
    public TimeSpan CycleStart;

    [ViewVariables]
    public int Transformations;

    /// <summary>
    /// After this many transformations Verity stays a demon.
    /// </summary>
    [ViewVariables]
    public int TransformLimit;
}

public enum VerityPhase : byte
{
    Assistant,
    Glitch,
    Monster,
    Demon,
}
