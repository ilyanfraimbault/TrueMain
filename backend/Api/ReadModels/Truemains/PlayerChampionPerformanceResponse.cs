using Core.Lol.Performance;
namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// How well a player plays a champion: the aggregate of TrueMain's per-match performance score
/// over their recent games on it. Always a 200 for a known account: a thin sample is reported
/// through <see cref="Games"/> versus <see cref="MinGames"/>, and below the floor every score
/// field is <c>null</c>.
/// </summary>
public sealed record PlayerChampionPerformanceResponse
{
    public int ChampionId { get; init; }

    /// <summary>The lane the sample was scoped to, or null when every lane was counted.</summary>
    public string? Position { get; init; }

    /// <summary>The major.minor patch the sample was scoped to, or null for every patch.</summary>
    public string? Patch { get; init; }

    /// <summary>Ranked solo/duo games on the champion that were actually graded.</summary>
    public int Games { get; init; }

    /// <summary>
    /// Sample floor below which the averages are suppressed, exposed so the empty state names the
    /// real number.
    /// </summary>
    public int MinGames { get; init; }

    /// <summary>
    /// Most recent games the panel looks at: the score is a form metric, not a career one, and the
    /// window bounds the read's cost.
    /// </summary>
    public int Window { get; init; }

    /// <summary>Mean 0–100 score over <see cref="Games"/>. Null below the floor.</summary>
    public double? AverageScore { get; init; }

    /// <summary>Best single game in the window. Null below the floor.</summary>
    public int? BestScore { get; init; }

    /// <summary>Worst single game in the window. Null below the floor.</summary>
    public int? WorstScore { get; init; }

    /// <summary>
    /// Share of the graded games the player topped their own side in (MVP on a
    /// win, ACE on a loss), 0..1. Null below the floor.
    /// </summary>
    public double? TopOfTeamRate { get; init; }

    /// <summary>
    /// Per-component averages, one entry per component of the model, in the
    /// model's own order. Empty below the floor.
    /// </summary>
    public IReadOnlyList<PlayerChampionPerformanceComponent> Components { get; init; }
        = Array.Empty<PlayerChampionPerformanceComponent>();
}

/// <summary>
/// One component of the score averaged over the sample, only over the games it was available in
/// (a game without timeline coverage is excluded from the laning average, not counted as zero),
/// so <see cref="Games"/> can be lower than the response's total.
/// </summary>
public sealed record PlayerChampionPerformanceComponent
{
    public PerformanceComponentKind Kind { get; init; }

    /// <summary>
    /// The role profile's nominal weight for this component on the 0..100 scale, averaged over the
    /// sample (a lane switch mid-sample lands between two profiles). Zero means the role does not
    /// grade it.
    /// </summary>
    public double Weight { get; init; }

    /// <summary>Mean 0..1 grade over the games where the component was available. Null when it never was.</summary>
    public double? Value { get; init; }

    /// <summary>Games the component was available in — the denominator of <see cref="Value"/>.</summary>
    public int Games { get; init; }
}
