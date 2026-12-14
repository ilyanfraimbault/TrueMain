namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// Shared rules for how a player's mains are surfaced across the truemain views, so the profile and
/// the leaderboard cannot disagree on how many champions define a player (which would show a
/// different primary/secondary lane on two pages).
/// </summary>
internal static class MainChampionsPolicy
{
    /// <summary>
    /// The most-played mains a player is represented by (ordered by PlayRate
    /// desc, then ChampionMatches desc). MainStatsCalculator can flag more than
    /// this many champions <c>IsMain</c> when coverage is thin
    /// (CriticalPlayRateThreshold drops to 0.1), so both the profile
    /// (ProfileQueryService.FetchMainsAsync) and the leaderboard
    /// (MainPositions.FetchAsync) cap to this slice.
    /// </summary>
    public const int Cap = 6;
}
