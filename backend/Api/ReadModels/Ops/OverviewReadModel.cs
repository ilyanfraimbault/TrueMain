namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Corpus counters for the admin dashboard landing panel, unscoped by queue or patch.
/// <para>
/// The match-side figures are planner estimates, printed with <c>≈</c>: exact counts are full
/// scans of the two largest tables and hit the API's statement timeout. They are null, with
/// <see cref="EstimatesUnknownReason"/>, when the estimates could not be read. Every other
/// figure is exact; <see cref="DistinctChampionsWithGames"/> as of the ingestor's last
/// <c>champion_game_counts</c> recount.
/// </para>
/// </summary>
public sealed record OverviewReadModel
{
    public int TrackedAccounts { get; init; }

    /// <summary>Planner estimate of the stored matches (<c>RawCorpusEstimates</c>).</summary>
    public long? TotalMatches { get; init; }

    /// <summary>Planner estimate of the stored participant rows (<c>RawCorpusEstimates</c>).</summary>
    public long? TotalParticipants { get; init; }

    /// <summary>
    /// Main-candidate counts keyed by their <c>MainCandidateStatus</c> name. Every status is present,
    /// zeros included, so the map is stable.
    /// </summary>
    public IReadOnlyDictionary<string, int> CandidatesByStatus { get; init; } =
        new Dictionary<string, int>();

    public int TotalMains { get; init; }

    public int TotalOtps { get; init; }

    public int DistinctChampionsWithGames { get; init; }

    public int DistinctChampionsWithMains { get; init; }

    /// <summary>Planner estimate of the matches played in the last 7 days.</summary>
    public long? MatchesLast7Days { get; init; }

    /// <summary>Planner estimate of the matches played in the last 30 days.</summary>
    public long? MatchesLast30Days { get; init; }

    /// <summary>Why the estimated figures are null, when they are.</summary>
    public string? EstimatesUnknownReason { get; init; }

    /// <summary>When this payload was computed: it is served from a short cache.</summary>
    public DateTime ComputedAtUtc { get; init; }
}
