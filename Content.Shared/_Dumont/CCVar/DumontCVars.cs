// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._Dumont.CCVar;

[CVarDefs]
public sealed partial class DumontCVars
{
    public static readonly CVarDef<bool> CurseEnabled =
        CVarDef.Create("dumont.curse.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Comma separated user ids that roll a curse when spawning on the station.
    /// </summary>
    public static readonly CVarDef<string> CurseUserIds =
        CVarDef.Create("dumont.curse.user_ids", "5f430e69-8cb9-4c1f-893d-50a5f9ae271e", CVar.SERVERONLY);

    public static readonly CVarDef<float> CurseDoubleChance =
        CVarDef.Create("dumont.curse.double_chance", 0.35f, CVar.SERVERONLY);

    /////// elections

    public static readonly CVarDef<bool> ElectionEnabled =
        CVarDef.Create("election.enabled", true, CVar.SERVERONLY);

    public static readonly CVarDef<string> ElectionUrl =
        CVarDef.Create("election.url",
            "https://resultados.tse.jus.br/oficial/ele2026/6258/dados/br/br-c0001-e006258-u.json",
            CVar.SERVERONLY);

    /// <summary>
    /// seconds between requests to the TSE
    /// </summary>
    public static readonly CVarDef<float> ElectionInterval =
        CVarDef.Create("election.interval", 30f, CVar.SERVERONLY);

    /// <summary>
    /// seconds into the round before candidates get picked and the screens go live
    /// </summary>
    public static readonly CVarDef<float> ElectionDelay =
        CVarDef.Create("election.delay", 900f, CVar.SERVERONLY);

    /// <summary>
    /// seconds into the round before the drop pod with the screen arrives
    /// </summary>
    public static readonly CVarDef<float> ElectionDelivery =
        CVarDef.Create("election.delivery", 300f, CVar.SERVERONLY);

    /// <summary>
    /// how many candidate slots to open while the TSE has not sent the list
    /// </summary>
    public static readonly CVarDef<int> ElectionCandidates =
        CVarDef.Create("election.candidates", 2, CVar.SERVERONLY);

    /// <summary>
    /// fakes a whole count in a few minutes, without asking the TSE
    /// </summary>
    public static readonly CVarDef<bool> ElectionTest =
        CVarDef.Create("election.test", false, CVar.SERVERONLY);

    /// <summary>
    /// seconds the fake count takes to go from 0 to 100%
    /// </summary>
    public static readonly CVarDef<float> ElectionTestDuration =
        CVarDef.Create("election.test_duration", 60f, CVar.SERVERONLY);

    #region Verity

    /// <summary>
    /// base url.
    /// </summary>
    public static readonly CVarDef<string> LlmPrimaryUrl =
        CVarDef.Create("llm.primary.url", "https://api.groq.com/openai/v1", CVar.SERVERONLY);

    public static readonly CVarDef<string> LlmPrimaryModel =
        CVarDef.Create("llm.primary.model", "openai/gpt-oss-120b", CVar.SERVERONLY);

    /// <summary>
    /// effort
    /// </summary>
    public static readonly CVarDef<string> LlmPrimaryReasoning =
        CVarDef.Create("llm.primary.reasoning", "low", CVar.SERVERONLY);

    public static readonly CVarDef<string> LlmPrimaryKey =
        CVarDef.Create("llm.primary.key", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// tokens per minute this provider allows, 0 = limit
    /// </summary>
    public static readonly CVarDef<int> LlmPrimaryTpm =
        CVarDef.Create("llm.primary.tpm", 12000, CVar.SERVERONLY);

    /// <summary>
    /// tried when the primary fails or is over its budget
    /// </summary>
    public static readonly CVarDef<string> LlmReserveUrl =
        CVarDef.Create("llm.reserve.url", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> LlmReserveModel =
        CVarDef.Create("llm.reserve.model", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> LlmReserveReasoning =
        CVarDef.Create("llm.reserve.reasoning", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> LlmReserveKey =
        CVarDef.Create("llm.reserve.key", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    public static readonly CVarDef<int> LlmReserveTpm =
        CVarDef.Create("llm.reserve.tpm", 0, CVar.SERVERONLY);

    /// <summary>
    /// seconds between Verity thoughts when nobody is talking near
    /// </summary>
    public static readonly CVarDef<float> VerityThinkInterval =
        CVarDef.Create("verity.think_interval", 12f, CVar.SERVERONLY);

    public static readonly CVarDef<float> VerityMinGap =
        CVarDef.Create("verity.min_gap", 3f, CVar.SERVERONLY);

    #endregion
}
