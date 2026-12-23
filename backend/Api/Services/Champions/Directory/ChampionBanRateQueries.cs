using Core.Lol.Ranking;
using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// Reads the ban aggregates for a set of patches as per-patch, per-champion ban rates, shared by the
/// directory, the tier list and the trend chart so they cannot disagree on a number.
/// </summary>
internal static class ChampionBanRateQueries
{
    /// <summary>
    /// One <see cref="BanRateScope"/> per patch with ban data, from <c>champion_ban_stats</c> and the
    /// <c>ban_scope_totals</c> denominators.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Null <c>bracketBands</c> reads the stored <see cref="EloBracket.All"/> row rather than summing
    /// bands: a match is folded into every band its players sat in, so bands overlap. A multi-band
    /// filter does sum, on both sides of the ratio, weighting a match by the bands it touched.
    /// </para>
    /// <para>
    /// A patch absent from the result has no ban data, which consumers must show as unknown, not as a
    /// zero rate: patches older than ban ingestion are legitimately missing.
    /// </para>
    /// </remarks>
    public static async Task<IReadOnlyDictionary<string, BanRateScope>> LoadAsync(
        TrueMainDbContext db,
        IReadOnlyCollection<string> patches,
        IReadOnlyList<string>? bracketBands,
        CancellationToken ct)
    {
        if (patches.Count == 0)
        {
            return new Dictionary<string, BanRateScope>(StringComparer.Ordinal);
        }

        // A non-null set, empty included, restricts: an empty set falling back to ALL would serve a
        // rejected filter the whole population under a rank label.
        var bands = bracketBands ?? [EloBracket.All];

        var totals = await db.BanScopeTotals
            .AsNoTracking()
            .Where(total => patches.Contains(total.Patch) && bands.Contains(total.EloBracket))
            .GroupBy(total => total.Patch)
            .Select(group => new { Patch = group.Key, Matches = group.Sum(total => (long)total.Matches) })
            .ToListAsync(ct);

        // A scope with no folded match carries nothing: dropped, so no consumer reads 0/0 as "never banned".
        var matchesByPatch = totals
            .Where(entry => entry.Matches > 0)
            .ToDictionary(entry => entry.Patch, entry => entry.Matches, StringComparer.Ordinal);

        if (matchesByPatch.Count == 0)
        {
            return new Dictionary<string, BanRateScope>(StringComparer.Ordinal);
        }

        var countedPatches = matchesByPatch.Keys.ToList();
        var banRows = await db.ChampionBanStats
            .AsNoTracking()
            .Where(stat => countedPatches.Contains(stat.Patch) && bands.Contains(stat.EloBracket))
            .GroupBy(stat => new { stat.Patch, stat.ChampionId })
            .Select(group => new
            {
                group.Key.Patch,
                group.Key.ChampionId,
                Bans = group.Sum(stat => (long)stat.Bans),
            })
            .ToListAsync(ct);

        var bansByPatch = banRows
            .GroupBy(row => row.Patch, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyDictionary<int, long>)group.ToDictionary(row => row.ChampionId, row => row.Bans),
                StringComparer.Ordinal);

        return matchesByPatch.ToDictionary(
            entry => entry.Key,
            entry => new BanRateScope(
                entry.Value,
                bansByPatch.GetValueOrDefault(entry.Key) ?? new Dictionary<int, long>()),
            StringComparer.Ordinal);
    }
}

/// <summary>
/// The two halves of a ban rate for one patch and elo filter: how many matches were
/// folded, and how many of them banned each champion.
/// </summary>
internal sealed record BanRateScope(long Matches, IReadOnlyDictionary<int, long> BansByChampion)
{
    /// <summary>
    /// Share of the scope's matches that banned <paramref name="championId"/>. No row means seen and
    /// never banned, so <c>0</c>; unknown is the whole scope being absent.
    /// </summary>
    public double RateFor(int championId)
        => RateMath.Rate(BansByChampion.GetValueOrDefault(championId), Matches);
}
