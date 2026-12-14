using Core.Coverage;

namespace Ingestor.Processes.Components.Coverage;

/// <summary>
/// Splits a run's budget across platforms from the coverage deficit.
///
/// <para>
/// A single cross-platform ordering makes each batch mirror the account pool it draws from, and every
/// batch feeds the pool that produced it: ingesting a match yields orphan participants of that region,
/// which the harvest turns into candidates and accounts of that region, which are then claimed first.
/// Without a counterweight the split is the fixed point of that loop.
/// </para>
///
/// <para>
/// The counterweight is deliberately not a configured per-region quota: that number would be a guess,
/// need re-tuning whenever a region is added, and keep spending on a region that no longer needs it.
/// The share follows how far a platform is from <c>Coverage:TargetMainsPerChampion</c>:
/// </para>
///
/// <code>
/// weight(p) = 1 + MeanDeficit(p)      // in [1, 2]
/// quota(p)  = budget * weight(p) / sum(weights)
/// </code>
///
/// <para>
/// The constant 1 keeps this a balancer rather than a switch: a fully covered platform keeps its even
/// share, so its established mains keep being refreshed. The deficit term is the bonus on top, up to
/// twice the share. It is self-damping: as a region fills, its weight decays towards 1 and the
/// allocation converges on an even split.
/// </para>
///
/// <para>
/// A quota is a floor, not a partition. Callers spill whatever a platform cannot fill to the ones that
/// can, like <c>Harvest:NewCandidateShare</c> and <c>MatchIngestion:EstablishedMainShare</c>, so a run
/// always spends its whole budget.
/// </para>
/// </summary>
public static class PlatformBudgetAllocator
{
    /// <summary>
    /// Apportions <paramref name="budget"/> across <paramref name="platforms"/> by coverage
    /// deficit. Every listed platform gets at least one slot when the budget allows, so a
    /// region can never be allocated out of the run entirely.
    /// </summary>
    /// <param name="platforms">The platforms in scope; duplicates and blanks are ignored.</param>
    /// <param name="budget">Total slots to split. Values below 1 are treated as 1.</param>
    /// <param name="coverage">
    /// The cycle's frozen coverage snapshot. A neutral snapshot yields an even split, which is
    /// the right cold-start behaviour: with no mains anywhere there is no reason to favour a
    /// region.
    /// </param>
    /// <returns>Slots per platform, keyed case-insensitively, summing to <paramref name="budget"/>.</returns>
    public static IReadOnlyDictionary<string, int> Allocate(
        IReadOnlyCollection<string> platforms,
        int budget,
        ChampionCoverageSnapshot coverage)
    {
        ArgumentNullException.ThrowIfNull(platforms);
        ArgumentNullException.ThrowIfNull(coverage);

        var scoped = platforms
            .Where(platform => !string.IsNullOrWhiteSpace(platform))
            .Select(platform => platform.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (scoped.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        var safeBudget = Math.Max(1, budget);
        var weights = scoped.ToDictionary(
            platform => platform,
            platform => CoverageDeficit.AllocationWeight(coverage.MeanDeficit(platform)),
            StringComparer.OrdinalIgnoreCase);
        var totalWeight = weights.Values.Sum();

        // Largest remainder, so the quotas sum to exactly the budget. Ties break on the platform id so two
        // identical states always allocate the same way.
        var exact = scoped.ToDictionary(
            platform => platform,
            platform => safeBudget * weights[platform] / totalWeight,
            StringComparer.OrdinalIgnoreCase);

        var quotas = scoped.ToDictionary(
            platform => platform,
            platform => (int)Math.Floor(exact[platform]),
            StringComparer.OrdinalIgnoreCase);

        var remaining = safeBudget - quotas.Values.Sum();
        foreach (var platform in scoped
                     .OrderByDescending(platform => exact[platform] - Math.Floor(exact[platform]))
                     .ThenBy(platform => platform, StringComparer.OrdinalIgnoreCase)
                     .Take(Math.Max(0, remaining)))
        {
            quotas[platform]++;
        }

        return EnsureEveryPlatformIsRepresented(scoped, quotas, safeBudget);
    }

    /// <summary>
    /// Lifts any platform floored to 0 up to 1, paying for it out of the largest quota: a region sitting
    /// out the run is the imbalance this allocator exists to correct. Only possible when a share rounds
    /// below 1, and skipped when the budget cannot cover one slot each.
    /// </summary>
    private static Dictionary<string, int> EnsureEveryPlatformIsRepresented(
        List<string> scoped,
        Dictionary<string, int> quotas,
        int budget)
    {
        if (budget < scoped.Count)
        {
            return quotas;
        }

        foreach (var starved in scoped.Where(platform => quotas[platform] == 0).ToList())
        {
            var donor = quotas
                .Where(entry => entry.Value > 1)
                .OrderByDescending(entry => entry.Value)
                .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Select(entry => entry.Key)
                .FirstOrDefault();

            if (donor is null)
            {
                break;
            }

            quotas[donor]--;
            quotas[starved]++;
        }

        return quotas;
    }
}
