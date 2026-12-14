using Core.Lol.Patches;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Draft;

public interface ILanePriorQueryService
{
    /// <summary>
    /// P(lane | champion) for each requested champion, weighted towards the
    /// current patch.
    /// </summary>
    Task<IReadOnlyDictionary<int, LanePrior>> GetAsync(
        IReadOnlyCollection<int> championIds,
        string? patch,
        CancellationToken ct);
}

/// <summary>
/// Where champions are played, read from the synergy baselines.
/// </summary>
/// <remarks>
/// <para>
/// <c>champion_synergy_baseline_stats</c> on the <c>ALLY</c> side is the only aggregate covering
/// the whole champion pool: the scope table only holds champions our population mains, which
/// would leave the rare picks, where a guess is most needed, with no distribution.
/// </para>
/// <para>
/// Patch weighting decays rather than switches: a fresh patch is empty for hours while the fold
/// drains, and reading only it would be blind on patch day, exactly when lanes move.
/// </para>
/// </remarks>
public sealed class LanePriorQueryService(TrueMainDbContext db) : ILanePriorQueryService
{
    /// <summary>
    /// Patches read back: enough to survive an empty current patch, few enough that a champion
    /// reworked into a new lane stops reading as its old one within a patch or two.
    /// </summary>
    private const int PatchesConsidered = 4;

    /// <summary>
    /// Weight multiplier per patch of age. At 0.5 a current patch of comparable volume outweighs every
    /// older one together, while an empty one simply yields.
    /// </summary>
    private const double PatchDecay = 0.5;

    public async Task<IReadOnlyDictionary<int, LanePrior>> GetAsync(
        IReadOnlyCollection<int> championIds,
        string? patch,
        CancellationToken ct)
    {
        if (championIds.Count == 0)
        {
            return new Dictionary<int, LanePrior>();
        }

        var ids = championIds.Distinct().ToList();

        var rows = await db.ChampionSynergyBaselineStats
            .AsNoTracking()
            .Where(b => b.Side == SynergyBaselineSide.Ally && ids.Contains(b.ChampionId))
            .GroupBy(b => new { b.ChampionId, b.TeamPosition, b.Patch })
            .Select(g => new LaneRow(
                g.Key.ChampionId,
                g.Key.TeamPosition,
                g.Key.Patch,
                g.Sum(b => b.Games)))
            .ToListAsync(ct);

        return BuildPriors(rows, PatchFilter.Normalize(patch), ids);
    }

    internal sealed record LaneRow(int ChampionId, string TeamPosition, string Patch, int Games);

    /// <summary>
    /// Folds the rows into one distribution per champion; separate from the query so the weighting,
    /// all of this service's judgement, is testable without a database.
    /// </summary>
    internal static IReadOnlyDictionary<int, LanePrior> BuildPriors(
        IReadOnlyCollection<LaneRow> rows,
        string? requestedPatch,
        IReadOnlyCollection<int> championIds)
    {
        var weights = PatchWeights(rows.Select(r => r.Patch), requestedPatch);

        var priors = new Dictionary<int, LanePrior>();
        foreach (var championId in championIds)
        {
            var championRows = rows.Where(r => r.ChampionId == championId).ToList();

            var weighted = championRows
                .GroupBy(r => r.TeamPosition, StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g => g.Sum(r => r.Games * weights.GetValueOrDefault(r.Patch, 0d)),
                    StringComparer.Ordinal);

            var total = weighted.Values.Sum();
            priors[championId] = new LanePrior
            {
                ChampionId = championId,
                // Seen only outside the window: an empty map reads as unseen, which the solver treats as uniform.
                ByLane = total <= 0
                    ? new Dictionary<string, double>()
                    : weighted.ToDictionary(e => e.Key, e => e.Value / total, StringComparer.Ordinal),
                Games = championRows.Sum(r => r.Games),
            };
        }

        return priors;
    }

    /// <summary>
    /// Weight per patch: 1 for the most recent, decaying with age.
    /// </summary>
    /// <remarks>
    /// Recency comes from sorting the patches we hold, not from counting back from today: we only
    /// know which patches we have data for. A named patch excludes anything newer, so the filter means
    /// the same as everywhere else.
    /// </remarks>
    private static Dictionary<string, double> PatchWeights(
        IEnumerable<string> patches,
        string? requestedPatch)
    {
        var ordered = patches
            .Distinct(StringComparer.Ordinal)
            .Where(p => requestedPatch is null || ComparePatches(p, requestedPatch) <= 0)
            .OrderDescending(Comparer<string>.Create(ComparePatches))
            .Take(PatchesConsidered)
            .ToList();

        return ordered
            .Select((patch, age) => (patch, weight: Math.Pow(PatchDecay, age)))
            .ToDictionary(e => e.patch, e => e.weight, StringComparer.Ordinal);
    }

    /// <summary>
    /// Patch order by <see cref="PatchVersion"/>, so <c>16.4</c> sorts before <c>16.10</c>;
    /// a string that is not a patch falls back to ordinal order.
    /// </summary>
    private static int ComparePatches(string left, string right)
        => PatchVersion.TryParse(left, out var leftVersion) && PatchVersion.TryParse(right, out var rightVersion)
            ? leftVersion.CompareTo(rightVersion)
            : string.CompareOrdinal(left, right);
}
