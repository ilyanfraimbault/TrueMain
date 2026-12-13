namespace Core.Lol.Performance;

/// <summary>The eight graded axes of <see cref="PerformanceScore"/>.</summary>
public enum PerformanceComponentKind
{
    /// <summary>KDA, capped so one blowout line cannot swamp the rest.</summary>
    Combat,

    /// <summary>Share of the team's kills the player took part in.</summary>
    KillParticipation,

    /// <summary>Share of the team's damage to champions.</summary>
    DamageShare,

    /// <summary>Share of the team's earned gold.</summary>
    GoldShare,

    /// <summary>CS per minute against a role reference.</summary>
    Farming,

    /// <summary>Vision score per minute against a role reference.</summary>
    Vision,

    /// <summary>Leads over the lane opponent at the laning-phase marks (≤ 15 min).</summary>
    Laning,

    /// <summary>Leads over the lane opponent at the post-laning marks (&gt; 15 min).</summary>
    MidGame,
}

/// <summary>
/// One graded axis of a <see cref="PerformanceScoreBreakdown"/>: its role weight, the player's
/// grade, and the share of the published score it carried after redistribution.
/// </summary>
public sealed record PerformanceComponentScore
{
    public PerformanceComponentKind Kind { get; init; }

    /// <summary>
    /// The role profile's nominal weight, on the profiles' 0..100 scale. Constant for a position.
    /// </summary>
    public double Weight { get; init; }

    /// <summary>
    /// The 0..1 grade, or <c>null</c> when the input this component needs is
    /// missing and the component was therefore dropped rather than scored 0.
    /// </summary>
    public double? Value { get; init; }

    /// <summary>
    /// Fraction of the published score this component carried, 0..1: <see cref="Weight"/>
    /// renormalised over the surviving components, zero when dropped, so
    /// <c>sum(EffectiveWeight × Value) × 100</c> reproduces the score.
    /// </summary>
    public double EffectiveWeight { get; init; }
}

/// <summary>
/// The published score with the per-component detail behind it: the explainable form of
/// <see cref="PerformanceScore.Compute"/>.
/// </summary>
public sealed record PerformanceScoreBreakdown
{
    /// <summary>The 0–100 score. Identical to what <see cref="PerformanceScore.Compute"/> returns.</summary>
    public int Score { get; init; }

    /// <summary>
    /// One entry per <see cref="PerformanceComponentKind"/>, always all eight in enum order, so a caller
    /// can index them positionally. Dropped components carry a <c>null</c> value.
    /// </summary>
    public IReadOnlyList<PerformanceComponentScore> Components { get; init; }
        = Array.Empty<PerformanceComponentScore>();
}
