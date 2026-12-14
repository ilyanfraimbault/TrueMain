namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// Every input that decides <em>which accounts</em> the leaderboard shows and
/// in what order they rank: the eligibility SQL, the dedication ranking and
/// both cache keys are all built on this one shape.
/// </summary>
/// <param name="Platforms">Platforms the leaderboard surfaces for this request, never empty.</param>
/// <param name="ChampionId">Restricts to mains of one champion, or null for any champion.</param>
/// <param name="Position">Normalised position (TOP/JUNGLE/...), or null for any position.</param>
/// <param name="MinGames">Ranked-games floor on the main row.</param>
/// <param name="OtpOnly">Restricts to one-trick-pony mains.</param>
internal sealed record LeaderboardFilter(
    string[] Platforms,
    int? ChampionId,
    string? Position,
    int MinGames,
    bool OtpOnly)
{
    /// <summary>
    /// Cache-key fragment for this filter shape. The per-page response cache and the dedication ranking
    /// cache both embed it, so a filter added here covers both.
    /// </summary>
    public string Key
    {
        get
        {
            // Sorted though callers normalise platforms already, so a caller with another order cannot split
            // the key. The "_" sentinel keeps a null distinct from any real filter value.
            var platformPart = string.Join(",", Platforms.OrderBy(p => p, StringComparer.Ordinal));
            var championPart = ChampionId?.ToString() ?? "_";
            var positionPart = Position ?? "_";
            var otpPart = OtpOnly ? "otp" : "_";
            return $"{platformPart}:{championPart}:{positionPart}:{MinGames}:{otpPart}";
        }
    }
}
