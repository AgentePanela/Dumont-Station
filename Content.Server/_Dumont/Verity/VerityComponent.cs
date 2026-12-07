using Robust.Shared.Prototypes;

namespace Content.Server._Dumont.Verity;

/// <summary>
/// It's me, It's Verity.
/// </summary>
[RegisterComponent]
public sealed partial class VerityComponent : Component
{
    [DataField]
    public float SeeRange = 7f;

    [DataField]
    public int MemorySize = 30;

    /// <summary>
    /// Mood lost per minute
    /// </summary>
    [DataField]
    public float MoodDecay = 1f;

    /// <summary>
    /// max mood the LLM can move in one thought, up or down.
    /// </summary>
    [DataField]
    public int MoodStep = 10;

    [DataField]
    public float GlitchMood = 60f;

    [DataField]
    public TimeSpan GlitchAfter = TimeSpan.FromMinutes(15);

    [DataField]
    public TimeSpan MonsterAfter = TimeSpan.FromMinutes(25);

    /// <summary>
    /// Mood after coming back as monster
    /// </summary>
    [DataField]
    public float RevertMood = 50f;

    [DataField]
    public int MinTransformLimit = 3;

    [DataField]
    public int MaxTransformLimit = 5;

    /// <summary>
    /// Each monster after the first hits this much harder.
    /// </summary>
    [DataField]
    public float DangerPerTransformation = 0.25f;

    /// <summary>
    /// For the LLM
    /// </summary>
    [DataField]
    public List<VerityActionEntry> Actions = new();

    [DataField]
    public int MaxThings = 12;

    /// <summary>
    /// Stopped following because it was told to stay.
    /// </summary>
    [ViewVariables]
    public bool Staying;

    /// <summary>
    /// What was listed to the LLM last thought.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Things = new();

    [ViewVariables]
    public EntityUid? Hunting;

    [ViewVariables]
    public string? Refusal;

    /// <summary>
    /// Lying stunned after coming back from the monster, shown with its own sprite.
    /// </summary>
    [ViewVariables]
    public TimeSpan? StunnedUntil;

    [ViewVariables]
    public uint? LastNanoChatSender;

    /// <summary>
    /// Newest NanoZap message read.
    /// </summary>
    [ViewVariables]
    public TimeSpan NanoChatRead;
}

[DataDefinition]
public sealed partial class VerityActionEntry
{
    /// <summary>
    /// What the LLM calls it.
    /// </summary>
    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField(required: true)]
    public EntProtoId Action;

    [DataField(required: true)]
    public List<VerityPhase> Phases = new();
}
