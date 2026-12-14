using Core.Lol.ItemContext;
using Data.BuildFacts;
using Data.Entities;
using Data.ItemContext;
using Ingestor.Options;

namespace Ingestor.Processes.Components.ItemContextAggregation;

/// <summary>
/// Turns the item-context counters into the verdicts the page reads: for each step of each slot (one
/// edge of the build tree), whether the item is <c>Core</c>, <c>Situational</c> or a
/// <c>Preference</c>, and, when situational, the situations that measurably move it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A situation only exists where the build branches.</b> Every rate is relative to its branch (the
/// games that reached the parent item and went on to complete something). An item no sibling competes with
/// (nothing else clears <c>MinAlternativeShare</c>) is <c>Core</c> whatever its rate.
/// </para>
/// <para>
/// <b>The rule.</b> Below <c>MinPickRate</c> of its branch an item is not worth a card; at or above
/// <c>CoreRate</c> it is taken whatever the draft. In between, and only on a branch with a real
/// alternative, every whitelisted axis is tested by contrasting its two ends (never the middle bucket), and
/// must clear three floors together: enough games in both buckets, an absolute lift worth reading, and
/// statistical significance. Any one alone lies: a large sample makes a two-point gap significant, and a
/// spectacular gap over eleven games is noise. An axis known at champion select outranks one that is not
/// whatever their lifts.
/// </para>
/// <para>
/// <b>Widening.</b> A thin bucket folds previous patches into both ends together (never one, or the two
/// rates would come from different windows) until the floor is met, up to <c>MaxPatchLookback</c>. The
/// window is recorded per finding. The class and the pick rate are never widened.
/// </para>
/// <para>
/// <b>Known limit: the lane opponent is not held out.</b> A team-level axis can be carried by one recurring
/// lane opponent; testing that would multiply the counters by the opponents a champion meets. The mechanical
/// whitelist blocks the absurd cases (<see cref="ItemContextWhitelist.Answers"/>).
/// </para>
/// </remarks>
public static class ItemContextVerdictBuilder
{
    private readonly record struct StatKey(
        ItemContextSlot Slot, int ParentItemId, int ItemId, ItemContextAxis Axis, ItemContextBucket Bucket, string Patch);

    private readonly record struct TotalKey(
        ItemContextSlot Slot, int ParentItemId, ItemContextAxis Axis, ItemContextBucket Bucket, string Patch);

    private readonly record struct BranchKey(ItemContextSlot Slot, int ParentItemId);

    private readonly record struct Counts(int Games, int Wins);

    public static IReadOnlyList<ChampionItemContextVerdict> Build(
        ItemContextScope scope,
        IReadOnlyList<ChampionItemContextStat> stats,
        IReadOnlyList<ChampionItemContextTotal> totals,
        IReadOnlyList<string> patchWindow,
        IReadOnlyDictionary<int, ItemMetadata> items,
        ItemContextAggregationOptions options,
        DateTime aggregatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(patchWindow);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(options);

        if (patchWindow.Count == 0)
        {
            return [];
        }

        var servedPatch = patchWindow[0];
        var statsByKey = stats.ToDictionary(
            row => new StatKey(row.Slot, row.ParentItemId, row.ItemId, row.Axis, row.Bucket, row.Patch),
            row => new Counts(row.Games, row.Wins));
        var totalsByKey = totals.ToDictionary(
            row => new TotalKey(row.Slot, row.ParentItemId, row.Axis, row.Bucket, row.Patch),
            row => new Counts(row.Games, row.Wins));

        var maxWindow = Math.Min(options.MaxPatchLookback + 1, patchWindow.Count);
        var verdicts = new List<ChampionItemContextVerdict>();

        // One verdict per step the served patch actually saw: the window deepens a finding, it never
        // resurrects an item. The boots' timing is a step number, not an item: nothing a card could name.
        var branches = stats
            .Where(row => row.Patch == servedPatch
                && row.Axis == ItemContextAxis.Overall
                && row.Slot != ItemContextSlot.BootsTiming)
            .GroupBy(row => new BranchKey(row.Slot, row.ParentItemId));

        foreach (var branch in branches)
        {
            var (slot, parentItemId) = (branch.Key.Slot, branch.Key.ParentItemId);
            var branchGames = totalsByKey
                .GetValueOrDefault(new TotalKey(slot, parentItemId, ItemContextAxis.Overall, ItemContextBucket.All, servedPatch))
                .Games;

            if (branchGames <= 0)
            {
                continue;
            }

            var siblings = branch
                .Select(row => (row.ItemId, Share: row.Games / (double)branchGames, row.Games, row.Wins))
                .ToList();

            foreach (var sibling in siblings)
            {
                if (sibling.Games <= 0 || sibling.Share < options.MinPickRate)
                {
                    continue;
                }

                // The whole point of the branch grain: an item nothing competes with was not
                // chosen over anything, so no situation is looked for and none is printed.
                var hasAlternative = siblings.Any(other =>
                    other.ItemId != sibling.ItemId && other.Share >= options.MinAlternativeShare);
                var isDecision = hasAlternative && sibling.Share < options.CoreRate;

                // An item the served patch's metadata no longer knows cannot be told which end
                // of an axis it answers, so it gets no sentence rather than a blind one.
                var findings = isDecision && items.TryGetValue(sibling.ItemId, out var item)
                    ? BuildFindings(slot, parentItemId, item, statsByKey, totalsByKey, patchWindow, maxWindow, options)
                    : [];

                verdicts.Add(new ChampionItemContextVerdict
                {
                    ChampionId = scope.ChampionId,
                    Position = scope.Position,
                    Patch = servedPatch,
                    Slot = slot,
                    ParentItemId = parentItemId,
                    ItemId = sibling.ItemId,
                    Games = sibling.Games,
                    Wins = sibling.Wins,
                    BranchGames = branchGames,
                    PickRate = sibling.Share,
                    Class = !isDecision
                        ? ItemContextClass.Core
                        : findings.Count > 0
                            ? ItemContextClass.Situational
                            : ItemContextClass.Preference,
                    PatchWindow = findings.Count > 0 ? findings.Max(finding => finding.PatchWindow) : 1,
                    Axes = findings,
                    AggregatedAtUtc = aggregatedAtUtc,
                });
            }
        }

        return verdicts;
    }

    private static List<ItemContextAxisFinding> BuildFindings(
        ItemContextSlot slot,
        int parentItemId,
        ItemMetadata item,
        IReadOnlyDictionary<StatKey, Counts> statsByKey,
        IReadOnlyDictionary<TotalKey, Counts> totalsByKey,
        IReadOnlyList<string> patchWindow,
        int maxWindow,
        ItemContextAggregationOptions options)
    {
        var findings = new List<ItemContextAxisFinding>();

        // The overlay-only axes are read by the next-item model, never judged into a verdict: the site has
        // no sentence for them.
        foreach (var axis in ItemContextAxes.OnSite)
        {
            var finding = Judge(slot, parentItemId, item, axis, statsByKey, totalsByKey, patchWindow, maxWindow, options);
            if (finding is not null)
            {
                findings.Add(finding);
            }
        }

        return [.. findings
            .OrderByDescending(finding => ItemContextAxes.IsDraftTime(finding.Axis))
            .ThenByDescending(finding => finding.Lift)
            .ThenByDescending(finding => finding.TotalIn + finding.TotalOut)
            .Take(options.MaxAxesPerVerdict)];
    }

    private static ItemContextAxisFinding? Judge(
        ItemContextSlot slot,
        int parentItemId,
        ItemMetadata item,
        ItemContextAxis axis,
        IReadOnlyDictionary<StatKey, Counts> statsByKey,
        IReadOnlyDictionary<TotalKey, Counts> totalsByKey,
        IReadOnlyList<string> patchWindow,
        int maxWindow,
        ItemContextAggregationOptions options)
    {
        for (var window = 1; window <= maxWindow; window++)
        {
            var highTotal = SumTotals(totalsByKey, slot, parentItemId, axis, ItemContextBucket.High, patchWindow, window);
            var lowTotal = SumTotals(totalsByKey, slot, parentItemId, axis, ItemContextBucket.Low, patchWindow, window);

            // Both ends widen together or neither does: two rates read off different patch
            // windows are not comparable, and the gap between them would not be a lift.
            if (highTotal < options.MinBucketGames || lowTotal < options.MinBucketGames)
            {
                continue;
            }

            var highGames = SumStats(statsByKey, slot, parentItemId, item.Id, axis, ItemContextBucket.High, patchWindow, window);
            var lowGames = SumStats(statsByKey, slot, parentItemId, item.Id, axis, ItemContextBucket.Low, patchWindow, window);

            var highRate = highGames / (double)highTotal;
            var lowRate = lowGames / (double)lowTotal;
            var highIsIn = highRate >= lowRate;

            var (bucket, gamesIn, totalIn, gamesOut, totalOut) = highIsIn
                ? (ItemContextBucket.High, highGames, highTotal, lowGames, lowTotal)
                : (ItemContextBucket.Low, lowGames, lowTotal, highGames, highTotal);

            // The end that takes the step more is not the item's reason when the item does not
            // answer it: that is the rival's finding seen in a mirror.
            if (!ItemContextWhitelist.Answers(item, slot, axis, bucket))
            {
                return null;
            }

            var lift = (gamesIn / (double)totalIn) - (gamesOut / (double)totalOut);
            if (lift < options.MinAbsoluteLift)
            {
                return null;
            }

            var z = ItemContextMath.TwoProportionZ(gamesIn, totalIn, gamesOut, totalOut);
            if (Math.Abs(z) < options.MinAbsoluteZ)
            {
                return null;
            }

            return new ItemContextAxisFinding
            {
                Axis = axis,
                Bucket = bucket,
                GamesIn = gamesIn,
                TotalIn = totalIn,
                GamesOut = gamesOut,
                TotalOut = totalOut,
                Lift = lift,
                Z = z,
                PatchWindow = window,
            };
        }

        return null;
    }

    private static int SumStats(
        IReadOnlyDictionary<StatKey, Counts> statsByKey,
        ItemContextSlot slot,
        int parentItemId,
        int itemId,
        ItemContextAxis axis,
        ItemContextBucket bucket,
        IReadOnlyList<string> patchWindow,
        int window)
    {
        var total = 0;
        for (var i = 0; i < window; i++)
        {
            total += statsByKey
                .GetValueOrDefault(new StatKey(slot, parentItemId, itemId, axis, bucket, patchWindow[i]))
                .Games;
        }

        return total;
    }

    private static int SumTotals(
        IReadOnlyDictionary<TotalKey, Counts> totalsByKey,
        ItemContextSlot slot,
        int parentItemId,
        ItemContextAxis axis,
        ItemContextBucket bucket,
        IReadOnlyList<string> patchWindow,
        int window)
    {
        var total = 0;
        for (var i = 0; i < window; i++)
        {
            total += totalsByKey
                .GetValueOrDefault(new TotalKey(slot, parentItemId, axis, bucket, patchWindow[i]))
                .Games;
        }

        return total;
    }
}
