using Core.Lol.Patches;
using Data;
using Data.Aggregation;
using Data.BuildFacts;
using Data.Entities;
using Data.ItemContext;
using Ingestor.Options;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes.Components.ItemContextAggregation;

/// <summary>A participant of an item-context batch: the nine others are only read for their champion, position and side.</summary>
internal sealed record ItemContextSeat(
    string MatchId, int ParticipantId, int ChampionId, int TeamId, string TeamPosition, bool Win);

/// <summary>A tracked participant's build: its final items and its item timeline.</summary>
internal sealed record ItemContextBuild(
    string MatchId, int ParticipantId, int[] FinalItems, List<ItemEvent> ItemEvents);

/// <summary>A match of an item-context batch.</summary>
internal sealed record ItemContextMatch(string GameVersion, string? Patch);

/// <summary>
/// What one batch of <c>ChampionItemContextAggregationProcess</c> reads, and its fold into the
/// item-context and component-order counters (#1450, #2183).
/// </summary>
internal sealed class ItemContextBatch
{
    private const int LaneLeadMinute = 15;

    private readonly IReadOnlyDictionary<string, ItemContextMatch> _matches;
    private readonly ChampionCohortSnapshot _cohort;
    private readonly IReadOnlyDictionary<string, List<ItemContextSeat>> _byMatch;
    private readonly IReadOnlyCollection<string> _cohortMatchIds;
    private readonly IReadOnlyDictionary<(string MatchId, int ParticipantId), ItemContextBuild> _builds;
    private readonly IReadOnlyDictionary<(string MatchId, int ParticipantId), List<ItemEvent>> _enemyTimelines;
    private readonly IReadOnlyDictionary<(string, int), int> _leads;

    private ItemContextBatch(
        IReadOnlyDictionary<string, ItemContextMatch> matches,
        ChampionCohortSnapshot cohort,
        IReadOnlyDictionary<string, List<ItemContextSeat>> byMatch,
        IReadOnlyCollection<string> cohortMatchIds,
        IReadOnlyDictionary<(string MatchId, int ParticipantId), ItemContextBuild> builds,
        IReadOnlyDictionary<(string MatchId, int ParticipantId), List<ItemEvent>> enemyTimelines,
        IReadOnlyDictionary<(string, int), int> leads)
    {
        _matches = matches;
        _cohort = cohort;
        _byMatch = byMatch;
        _cohortMatchIds = cohortMatchIds;
        _builds = builds;
        _enemyTimelines = enemyTimelines;
        _leads = leads;
    }

    /// <summary>Whether a match of the batch holds a cohort member; when none does, nothing folds.</summary>
    public bool HasCohort => _cohortMatchIds.Count > 0;

    /// <summary>
    /// Loads the batch of <paramref name="matchIds"/>. The heavy reads — the tracked builds, the
    /// enemies' timelines and the lane snapshots — are skipped when no match holds a cohort member.
    /// </summary>
    public static async Task<ItemContextBatch> LoadAsync(TrueMainDbContext db, List<string> matchIds, CancellationToken ct)
    {
        var matches = await db.Matches
            .AsNoTracking()
            .Where(m => matchIds.Contains(m.Id))
            .Select(m => new { m.Id, m.GameVersion, m.Patch })
            .ToDictionaryAsync(m => m.Id, m => new ItemContextMatch(m.GameVersion, m.Patch), ct);

        var cohort = await ChampionCohort.LoadAsync(db, matchIds, ct);

        var slim = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId))
            .Select(p => new ItemContextSeat(
                p.MatchId, p.ParticipantId, p.ChampionId, p.TeamId, p.TeamPosition, p.Win))
            .ToListAsync(ct);

        var cohortMatchIds = slim
            .Where(p => cohort.Includes(p.MatchId, p.ParticipantId))
            .Select(p => p.MatchId)
            .ToHashSet(StringComparer.Ordinal);

        if (cohortMatchIds.Count == 0)
        {
            return new ItemContextBatch(
                matches,
                cohort,
                new Dictionary<string, List<ItemContextSeat>>(),
                cohortMatchIds,
                new Dictionary<(string, int), ItemContextBuild>(),
                new Dictionary<(string, int), List<ItemEvent>>(),
                new Dictionary<(string, int), int>());
        }

        // The item timelines, the one heavy column here, are loaded only for the tracked
        // participants of the matches that actually have a cohort member — a couple of rows
        // per match instead of ten, which is what keeps this fold's working set flat.
        var builds = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => cohortMatchIds.Contains(p.MatchId) && p.RiotAccountId != null)
            .Select(p => new ItemContextBuild(
                p.MatchId,
                p.ParticipantId,
                FinalInventory.Of(p.Item0, p.Item1, p.Item2, p.Item3, p.Item4, p.Item5, p.RoleBoundItemId),
                p.ItemEvents))
            .ToDictionaryAsync(row => (row.MatchId, row.ParticipantId), ct);

        // The enemies' timelines, for the in-game axes (#1750): one query per side, the tracked
        // ones already in hand with the builds.
        var enemyTimelines = await BuiltAxisTimelines.LoadAsync(
            db,
            slim.Where(p => cohortMatchIds.Contains(p.MatchId) && cohort.Includes(p.MatchId, p.ParticipantId)).Select(p => (p.MatchId, p.TeamId)),
            slim.Select(p => (p.MatchId, p.TeamId)),
            ct);

        var leads = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => cohortMatchIds.Contains(s.MatchId) && s.IntervalMinute == LaneLeadMinute)
            .Select(s => new { s.MatchId, s.ParticipantId, s.TotalGold })
            .ToDictionaryAsync(s => (s.MatchId, s.ParticipantId), s => s.TotalGold, ct);

        return new ItemContextBatch(
            matches,
            cohort,
            slim.GroupBy(p => p.MatchId).ToDictionary(g => g.Key, g => g.ToList()),
            cohortMatchIds,
            builds,
            enemyTimelines,
            leads);
    }

    /// <summary>
    /// Folds every cohort member of the batch with a build into <paramref name="accumulator"/> and
    /// <paramref name="componentOrders"/>, and returns how many were folded.
    /// </summary>
    public async Task<int> FoldAsync(
        TrueMainDbContext db,
        ItemContextPatchData patchData,
        BuiltAxisDistribution distribution,
        ItemContextAggregationOptions settings,
        ItemContextAccumulator accumulator,
        ComponentOrderAccumulator componentOrders,
        CancellationToken ct)
    {
        var folded = 0;

        foreach (var matchId in _cohortMatchIds)
        {
            var match = _matches[matchId];
            var patch = match.Patch ?? PatchVersion.Normalize(match.GameVersion);
            if (string.IsNullOrEmpty(patch) || !_cohort.IncludesMatch(matchId))
            {
                continue;
            }

            var metadata = await patchData.MetadataAsync(patch, match.GameVersion, ct);
            var profiles = await patchData.ProfilesAsync(db, patch, ct);
            var catalog = await patchData.CatalogAsync(patch, match.GameVersion, ct);
            var roster = _byMatch[matchId];

            foreach (var self in roster)
            {
                if (!_cohort.Includes(matchId, self.ParticipantId)
                    || !_builds.TryGetValue((matchId, self.ParticipantId), out var build))
                {
                    continue;
                }

                FoldSeat(matchId, patch, roster, self, build, metadata, profiles, catalog, distribution, settings, accumulator, componentOrders);
                folded++;
            }
        }

        return folded;
    }

    private void FoldSeat(
        string matchId,
        string patch,
        List<ItemContextSeat> roster,
        ItemContextSeat self,
        ItemContextBuild build,
        IReadOnlyDictionary<int, ItemMetadata> metadata,
        ChampionProfileSnapshot profiles,
        BuiltItemCatalog catalog,
        BuiltAxisDistribution distribution,
        ItemContextAggregationOptions settings,
        ItemContextAccumulator accumulator,
        ComponentOrderAccumulator componentOrders)
    {
        var opponent = roster.FirstOrDefault(other =>
            other.TeamPosition == self.TeamPosition && other.TeamId != self.TeamId);

        var axes = DraftAxisEvaluator.Evaluate(
            new DraftContext(
                Side(roster.Where(other => other.TeamId != self.TeamId), profiles),
                Side(roster.Where(other => other.TeamId == self.TeamId && other.ParticipantId != self.ParticipantId), profiles),
                opponent is null ? null : profiles.Find(opponent.ChampionId, opponent.TeamPosition),
                GoldLead(matchId, self, opponent)),
            settings.Axes);

        var scope = new ItemContextScope(self.ChampionId, self.TeamPosition, patch);
        var slots = ItemContextSlotResolver.Resolve(build.ItemEvents, build.FinalItems, metadata);

        // A team sum missing one enemy is not a smaller sum: no enemy-team axis then.
        var enemies = roster.Where(other => other.TeamId != self.TeamId).Select(other => Timeline(matchId, other)).ToList();
        var branchAxes = BuiltBranchAxes.Resolve(
            slots.GetValueOrDefault(ItemContextSlot.Build, []),
            enemies.Count > 0 && enemies.TrueForAll(timeline => timeline is not null) ? [.. enemies.OfType<IReadOnlyList<ItemEvent>>()] : null,
            opponent is null ? null : Timeline(matchId, opponent),
            catalog,
            settings.BuiltAxes,
            distribution);

        foreach (var (slot, edges) in slots)
        {
            accumulator.Add(scope, slot, edges, axes, self.Win, slot == ItemContextSlot.Build ? branchAxes : null);
        }

        // The component order (#2183) reads the same timeline, for the items just resolved.
        componentOrders.Add(scope, ComponentOrderResolver.Resolve(build.ItemEvents, ItemContextSlotResolver.CompletedItems(slots), metadata));
    }

    private IReadOnlyList<ItemEvent>? Timeline(string matchId, ItemContextSeat participant)
    {
        var key = (matchId, participant.ParticipantId);
        var events = _builds.TryGetValue(key, out var tracked) ? tracked.ItemEvents : _enemyTimelines.GetValueOrDefault(key);
        return events is { Count: > 0 } ? events : null;
    }

    private double? GoldLead(string matchId, ItemContextSeat self, ItemContextSeat? opponent)
        => opponent is not null
            && _leads.TryGetValue((matchId, self.ParticipantId), out var mine)
            && _leads.TryGetValue((matchId, opponent.ParticipantId), out var theirs)
                ? mine - theirs
                : null;

    private static DraftSide Side(IEnumerable<ItemContextSeat> members, ChampionProfileSnapshot profiles)
    {
        var facts = new List<ChampionProfileFacts>();
        var missing = 0;
        foreach (var member in members)
        {
            var resolved = profiles.Find(member.ChampionId, member.TeamPosition);
            if (resolved is null)
            {
                missing++;
            }
            else
            {
                facts.Add(resolved);
            }
        }

        return new DraftSide(facts, missing);
    }
}
