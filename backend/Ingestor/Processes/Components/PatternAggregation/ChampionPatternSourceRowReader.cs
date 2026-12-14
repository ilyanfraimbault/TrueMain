using Core.Lol.Map;
using Core.Lol.Ranking;
using Data;
using Data.Aggregation;
using Data.BuildFacts;
using Ingestor.Processes.Components.Retention;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes.Components.PatternAggregation;

public sealed class ChampionPatternSourceRowReader(
    IDbContextFactory<TrueMainDbContext> dbContextFactory)
{
    /// <summary>
    /// The header aggregate's own floor, strictly above <see cref="ChampionCohort.MinimumGameDurationSeconds"/>:
    /// it reads build and skill order out of the timeline, and a game decided at 8 minutes has neither
    /// worth folding. It excludes every remake the shared rule does, plus early surrenders. A test pins
    /// the ordering.
    /// </summary>
    internal const int MinimumAggregatedGameDurationSeconds = 15 * 60;

    /// <summary>
    /// The (patch, platform) pairs this run may rebuild aggregates for: each platform's
    /// <c>MatchDataRetention:RetainedPatchCount</c> most recent patches, the window
    /// <c>MatchDataRetentionProcess</c> keeps raw matches for.
    ///
    /// <para>
    /// Not "every (patch, platform) that still has a match": old games keep arriving after their patch
    /// retired (a harvested account's history, a backfill) until retention's next pass, and a retired
    /// patch flickering back into the set would un-freeze it and replace its history with a rebuild over
    /// the stragglers, or, entering mid-run, be rebuilt outside the cleanup set and fail on a duplicate key.
    /// </para>
    ///
    /// <para>
    /// The invariant: the window is a single snapshot per run, and every scope written comes from inside
    /// it. The caller threads this set into the source-row load as well as the cleanup; a patch that
    /// enters the window mid-run is picked up by the next run.
    /// </para>
    /// </summary>
    internal async Task<IReadOnlySet<(string GameVersion, string PlatformId)>> LoadLivePatchKeysAsync(
        int queueId,
        int retainedPatchCount,
        CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var retainedPatchesByPlatform = await RetainedPatchWindow.LoadAsync(
            db, queueId, Math.Max(1, retainedPatchCount), ct);
        return RetainedPatchWindow.ToPatchPlatformPairs(retainedPatchesByPlatform);
    }

    /// <summary>
    /// Sends every match of the retained window back to the aggregation
    /// (<c>PatternAggregation:RebuildAll</c>), so this run rebuilds every live slice.
    /// </summary>
    internal async Task<int> RequeueWindowAsync(
        int queueId,
        IReadOnlySet<(string GameVersion, string PlatformId)> livePatchKeys,
        CancellationToken ct)
    {
        var windowPatches = livePatchKeys.Select(key => key.GameVersion).Distinct().ToList();
        var windowPlatforms = livePatchKeys.Select(key => key.PlatformId).Distinct().ToList();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        // The cross product of the two lists can reach a retired-patch straggler; it is
        // simply flagged again without work, like any pending match outside the window.
        return await db.Matches
            .Where(match => match.QueueId == queueId
                && match.PatternAggregated
                && windowPlatforms.Contains(match.PlatformId)
                && windowPatches.Contains(match.Patch ?? match.GameVersion))
            .ExecuteUpdateAsync(setters => setters.SetProperty(match => match.PatternAggregated, false), ct);
    }

    /// <summary>
    /// The pending matches, oldest id first. A match is pending until its timeline is in: the
    /// aggregation reads build and skill order out of it, so flagging a match before then would leave
    /// its games out for good. Read once per run, before any slice is rebuilt; see
    /// <c>ChampionPatternAggregationProcess</c> for why that order matters.
    /// </summary>
    internal async Task<List<string>> LoadPendingMatchIdsAsync(int queueId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        // IX_matches_pattern_pending: the pending tail, not the table.
        return await db.Matches
            .AsNoTracking()
            .Where(match => match.QueueId == queueId && !match.PatternAggregated && match.TimelineIngested)
            .OrderBy(match => match.Id)
            .Select(match => match.Id)
            .ToListAsync(ct);
    }

    /// <summary>
    /// The slices <paramref name="matchIds"/> touch. Every tracked participant marks its
    /// slice, main or not: whether the slice holds anything is the rebuild's decision, and a
    /// demoted player's slice has to be rebuilt to empty. A match outside the retained window
    /// marks nothing — that patch is frozen — and is flagged all the same.
    /// </summary>
    internal async Task<HashSet<AggregateSliceKey>> LoadSlicesAsync(
        IReadOnlyCollection<string> matchIds,
        IReadOnlySet<(string GameVersion, string PlatformId)> livePatchKeys,
        CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        var touched = await (
            from match in db.Matches.AsNoTracking()
            join participant in db.MatchParticipants.AsNoTracking() on match.Id equals participant.MatchId
            where matchIds.Contains(match.Id) && participant.RiotAccountId != null
            select new
            {
                RiotAccountId = participant.RiotAccountId!.Value,
                participant.ChampionId,
                GameVersion = match.Patch ?? match.GameVersion,
                match.PlatformId
            })
            .Distinct()
            .ToListAsync(ct);

        return touched
            .Where(slice => livePatchKeys.Contains((slice.GameVersion, slice.PlatformId)))
            .Select(slice => new AggregateSliceKey(slice.RiotAccountId, slice.ChampionId, slice.GameVersion, slice.PlatformId))
            .ToHashSet();
    }

    /// <summary>Flags matches whose slices this run has rebuilt.</summary>
    internal async Task MarkAggregatedAsync(IReadOnlyCollection<string> matchIds, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await db.Matches
            .Where(match => matchIds.Contains(match.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(match => match.PatternAggregated, true), ct);
    }

    // `includeNonMains` folds the non-main population too (`MainAnalysis:AggregateNonMainPopulation`).
    // Off by default: it multiplies the source rows on the process with the highest memory footprint.
    //
    // Reads every retained game of the slices' accounts on the slices' champions, then keeps the
    // slices asked for: the two lists are a superset of the slice set only across accounts of the same
    // batch, which is a few rows, not a patch.
    internal async Task<List<AggregateSourceRow>> LoadSourceRowsAsync(
        int queueId,
        IReadOnlyCollection<AggregateSliceKey> slices,
        bool includeNonMains,
        CancellationToken ct)
    {
        var sliceSet = slices.ToHashSet();
        if (sliceSet.Count == 0)
        {
            return [];
        }

        var accountIds = sliceSet.Select(slice => slice.RiotAccountId).Distinct().ToList();
        var championIds = sliceSet.Select(slice => slice.ChampionId).Distinct().ToList();
        var windowPatches = sliceSet.Select(slice => slice.GameVersion).Distinct().ToList();
        var windowPlatforms = sliceSet.Select(slice => slice.PlatformId).Distinct().ToList();

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        var sourceRows = await (
            from participant in db.MatchParticipants.AsNoTracking()
            join match in db.Matches.AsNoTracking() on participant.MatchId equals match.Id
            // LEFT JOIN, and no IsMain predicate: main-ness is carried onto the
            // row rather than used to exclude it, so the aggregate holds both
            // populations and reads choose between them. A participant the main
            // analysis has never scored yields no stat row at all and is simply
            // not a main.
            join statCandidate in db.MainChampionStats.AsNoTracking()
                on new { match.PlatformId, participant.Puuid, participant.ChampionId }
                equals new { statCandidate.PlatformId, statCandidate.Puuid, statCandidate.ChampionId }
                into statMatches
            from stat in statMatches.DefaultIfEmpty()
            where (includeNonMains || (stat != null && stat.IsMain))
                && participant.RiotAccountId != null
                && accountIds.Contains(participant.RiotAccountId.Value)
                && championIds.Contains(participant.ChampionId)
                && match.QueueId == queueId
                && match.TimelineIngested
                && windowPlatforms.Contains(match.PlatformId)
                && windowPatches.Contains(match.Patch ?? match.GameVersion)
            select new AggregateSourceRow
            {
                MatchId = match.Id,
                ParticipantId = participant.ParticipantId,
                ChampionId = participant.ChampionId,
                // Same normalisation the live keys use, read from the stored generated column; the raw-version
                // fallback is the COALESCE.
                GameVersion = match.Patch ?? match.GameVersion,
                PlatformId = match.PlatformId,
                QueueId = match.QueueId,
                GameStartTimeUtc = match.GameStartTimeUtc,
                GameDurationSeconds = match.GameDurationSeconds,
                RiotAccountId = participant.RiotAccountId!.Value,
                IsMain = stat != null && stat.IsMain,
                Win = participant.Win,
                Kills = participant.Kills,
                Deaths = participant.Deaths,
                Assists = participant.Assists,
                Position = LanePositions.Normalize(participant.TeamPosition),
                EloBracket = participant.EloBracket == string.Empty ? EloBracket.Unranked : participant.EloBracket,
                Summoner1Id = participant.Summoner1Id,
                Summoner2Id = participant.Summoner2Id,
                PrimaryStyleId = participant.PrimaryStyleId,
                SubStyleId = participant.SubStyleId,
                PerksOffense = participant.PerksOffense,
                PerksFlex = participant.PerksFlex,
                PerksDefense = participant.PerksDefense,
                ItemEvents = participant.ItemEvents,
                SkillEvents = participant.SkillEvents,
                Item0 = participant.Item0,
                Item1 = participant.Item1,
                Item2 = participant.Item2,
                Item3 = participant.Item3,
                Item4 = participant.Item4,
                Item5 = participant.Item5,
                RoleBoundItemId = participant.RoleBoundItemId
            })
            .ToListAsync(ct);

        var filtered = sourceRows
            .Where(row => sliceSet.Contains(new AggregateSliceKey(row.RiotAccountId, row.ChampionId, row.GameVersion, row.PlatformId)))
            .Where(HasCompleteCorrelatedTimeline)
            .ToList();

        await HydratePerkSelectionsAsync(db, filtered, ct);
        return filtered;
    }

    private static async Task HydratePerkSelectionsAsync(
        TrueMainDbContext db,
        IReadOnlyCollection<AggregateSourceRow> sourceRows,
        CancellationToken ct)
    {
        if (sourceRows.Count == 0)
        {
            return;
        }

        var matchIds = sourceRows.Select(row => row.MatchId).Distinct().ToList();

        var perkRows = await (
            from selection in db.ParticipantPerkSelections.AsNoTracking()
            join catalog in db.PerkSelectionCatalogs.AsNoTracking()
                on selection.PerkSelectionCatalogId equals catalog.Id
            where matchIds.Contains(selection.MatchId)
            select new
            {
                selection.MatchId,
                selection.ParticipantId,
                catalog.SelectionIndex,
                catalog.PerkId,
                catalog.StyleDescription
            })
            .ToListAsync(ct);

        var perksByParticipant = perkRows
            .GroupBy(row => (row.MatchId, row.ParticipantId))
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var row in sourceRows)
        {
            if (!perksByParticipant.TryGetValue((row.MatchId, row.ParticipantId), out var perks))
            {
                continue;
            }

            var primary = perks
                .Where(perk => string.Equals(perk.StyleDescription, "primaryStyle", StringComparison.OrdinalIgnoreCase))
                .OrderBy(perk => perk.SelectionIndex)
                .ToList();
            // Ordered by perk id, not by SelectionIndex like the primary tree. In the primary tree the
            // selection index coincides with the tree row, so it is canonical; in the secondary tree the player
            // picks two runes from three free rows in any order, so the index is click order, and one rune page
            // would be stored as two rows that the unique index cannot tell apart.
            //
            // Perk id rather than tree row: the row is not stored backend-side, and Riot assigns ids within a
            // tree in row order, so ordering by id reproduces the tree order in practice.
            var secondary = perks
                .Where(perk => string.Equals(perk.StyleDescription, "subStyle", StringComparison.OrdinalIgnoreCase))
                .OrderBy(perk => perk.PerkId)
                .ToList();

            row.PrimaryKeystoneId = primary.ElementAtOrDefault(0)?.PerkId ?? 0;
            row.PrimaryPerk1Id = primary.ElementAtOrDefault(1)?.PerkId ?? 0;
            row.PrimaryPerk2Id = primary.ElementAtOrDefault(2)?.PerkId ?? 0;
            row.PrimaryPerk3Id = primary.ElementAtOrDefault(3)?.PerkId ?? 0;
            row.SecondaryPerk1Id = secondary.ElementAtOrDefault(0)?.PerkId ?? 0;
            row.SecondaryPerk2Id = secondary.ElementAtOrDefault(1)?.PerkId ?? 0;
        }
    }

    private static bool HasCompleteCorrelatedTimeline(AggregateSourceRow row)
    {
        var purchaseCount = row.ItemEvents.Count(itemEvent =>
            itemEvent.ItemId > 0
            && itemEvent.EventType.Equals(ItemEventTypes.Purchased, StringComparison.OrdinalIgnoreCase));
        var normalSkillLevelUps = row.SkillEvents.Count(skillEvent =>
            skillEvent.LevelUpType.Equals("NORMAL", StringComparison.OrdinalIgnoreCase));

        return purchaseCount > 0
            && row.GameDurationSeconds >= MinimumAggregatedGameDurationSeconds
            && normalSkillLevelUps >= 3
            && !string.IsNullOrWhiteSpace(row.Position);
    }
}
