namespace Core.Lol.Performance;

/// <summary>
/// One timeline mark's lead over the lane opponent: the detail page's @15 comparison, generalised
/// to every mark the ingestor stores. A mark exists only when both sides have a snapshot, so a game
/// that ended early carries fewer marks, never a zeroed one.
/// </summary>
/// <param name="Minute">The canonical mark this lead was measured at (5, 10, 15, 20, 30).</param>
/// <param name="GoldDiff">Total-gold lead over the lane opponent at that mark.</param>
/// <param name="CsDiff">Lane minions + neutral monsters lead at that mark.</param>
/// <param name="XpDiff">Experience lead at that mark.</param>
public readonly record struct LaneLead(int Minute, int GoldDiff, int CsDiff, int XpDiff);

/// <summary>
/// Everything <see cref="PerformanceScore"/> needs to grade one participant: stored end-of-game
/// totals and the per-mark lane leads, so scoring stays a pure function with no persistence or
/// Riot coupling.
/// </summary>
public sealed record PerformanceScoreInput
{
    /// <summary>
    /// Riot team position (TOP / JUNGLE / MIDDLE / BOTTOM / UTILITY). Selects the
    /// role weight profile; anything else falls back to the neutral profile.
    /// </summary>
    public string TeamPosition { get; init; } = string.Empty;

    public int Kills { get; init; }

    public int Deaths { get; init; }

    public int Assists { get; init; }

    /// <summary>Total kills scored by this participant's team. 0 disables the kill-participation component.</summary>
    public int TeamKills { get; init; }

    public int DamageToChampions { get; init; }

    /// <summary>Sum of the team's damage to champions. 0 disables the damage-share component.</summary>
    public int TeamDamageToChampions { get; init; }

    public int GoldEarned { get; init; }

    /// <summary>Sum of the team's earned gold. 0 disables the gold-share component.</summary>
    public int TeamGoldEarned { get; init; }

    /// <summary>Lane minions + neutral monsters.</summary>
    public int Cs { get; init; }

    public int VisionScore { get; init; }

    /// <summary>Game length in minutes. 0 or less disables every per-minute component.</summary>
    public double GameDurationMinutes { get; init; }

    /// <summary>
    /// Leads over the lane opponent at each mark both sides have a snapshot for. Marks up to
    /// <see cref="PerformanceScore.LaningPhaseLastMinute"/> feed the laning component, later ones the
    /// mid game; an empty list drops both. Order is irrelevant and duplicate minutes count as separate
    /// marks, so the caller need not sort or de-duplicate.
    /// </summary>
    public IReadOnlyList<LaneLead> LaneLeads { get; init; } = Array.Empty<LaneLead>();
}
