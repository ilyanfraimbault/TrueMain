namespace Core.Lol.Ranking;

/// <summary>
/// Resolves the per-game <see cref="EloBracket"/> band for a tracked account from the
/// <c>rank_snapshots</c> capture nearest a match's start. Ties break toward the earlier capture, so a
/// game always buckets the same way across re-runs.
/// <para>
/// Shared by every writer that stamps a per-game band, so they derive brackets identically. The
/// nearest-capture reduction is in memory (a correlated "nearest" subquery does not translate to
/// efficient SQL), so callers load the candidate snapshots first.
/// </para>
/// </summary>
public static class EloBracketResolver
{
    /// <summary>
    /// Returns the band for the snapshot nearest to <paramref name="gameStartUtc"/>,
    /// or <see cref="EloBracket.Unranked"/> when there are no snapshots.
    /// </summary>
    public static string FromNearestSnapshot(
        IReadOnlyCollection<(DateTime CapturedAtUtc, string? Tier)> snapshots,
        DateTime gameStartUtc)
    {
        if (snapshots.Count == 0)
        {
            return EloBracket.Unranked;
        }

        var nearest = snapshots
            .OrderBy(snapshot => Math.Abs((snapshot.CapturedAtUtc - gameStartUtc).Ticks))
            .ThenBy(snapshot => snapshot.CapturedAtUtc)
            .First();

        return EloBracket.FromTier(nearest.Tier);
    }
}
