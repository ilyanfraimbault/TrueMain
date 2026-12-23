using Core.Lol.Lane;
using Core.Options;
using Data;
using Data.Aggregation;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Options;
using Ingestor.Processes.Components.IncrementalFolds;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

/// <summary>
/// Incrementally pre-aggregates the champion page's lane-matchup slice into <c>champion_matchup_stats</c>:
/// the game counters (<c>Games</c> / <c>Wins</c>) and the lane counters the 15-minute snapshots decide.
///
/// Each match is folded exactly once (gated by <see cref="Match.MatchupLeadAggregated"/>) into additive
/// rows via <c>ON CONFLICT DO UPDATE SET x = x + EXCLUDED.x</c>, so a cycle's cost scales with the matches
/// ingested since the last run. Rows are stored without the games floor: the read side folds them to the
/// requested patch scope and floors the merged total. The champion side is <see cref="ChampionCohort"/>.
///
/// <para>
/// <b>One pass for both halves.</b> The row key includes <c>match_participants.elo_bracket</c>, which
/// <see cref="MatchParticipantEloBracketEnrichmentProcess"/> stamps later while the fetch lane ingests
/// concurrently. Separate passes could put the two halves of one match on two rows, leaving
/// <c>LaneGames</c> above <c>Games</c>.
/// </para>
///
/// <para>
/// <b>Three lane counters, not two.</b> Lanes inside the gold band are neither won nor lost, so wins and
/// losses are stored separately, and <c>LaneGames</c> (lanes that could be judged at all) stays distinct
/// from <c>Games</c>: a match that ended before 15 minutes is a game but not a judgeable lane.
/// <c>Games >= LaneGames</c> always holds.
/// </para>
///
/// <para>
/// <b>The magnitudes beside them.</b> The raw gold gap is summed into <c>LaneGoldDiffSum</c> over
/// <c>LaneGoldDiffGames</c>, so the read side can move its band edges without re-folding. The XP gap is
/// summed the same way and is not derivable from gold: a lane won on kills while losing waves shows one
/// without the other.
/// </para>
/// </summary>
[PipelineStep(JobMode.MatchupLeadAggregationOnly)]
public sealed class ChampionMatchupLeadAggregationProcess(
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<MatchupLeadAggregationOptions> options,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : IIngestorProcess
{
    private const int LaneOutcomeMinute = 15;

    private static readonly AdditiveUpsert<KeyValuePair<MatchupKey, MatchupAccumulator>> MatchupsUpsert =
        new AdditiveUpsert<KeyValuePair<MatchupKey, MatchupAccumulator>>("champion_matchup_stats")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("TeamPosition", "text", r => r.Key.TeamPosition)
            .Key("OpponentChampionId", "integer", r => r.Key.OpponentChampionId)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key("elo_bracket", "text", r => r.Key.EloBracket)
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins)
            .Sum("LaneGames", "integer", r => r.Value.LaneGames)
            .Sum("LaneWins", "integer", r => r.Value.LaneWins)
            .Sum("LaneLosses", "integer", r => r.Value.LaneLosses)
            .Sum("LaneGoldDiffSum", "bigint", r => r.Value.LaneGoldDiffSum)
            .Sum("LaneGoldDiffGames", "integer", r => r.Value.LaneGoldDiffGames)
            .Sum("LaneXpDiffSum", "bigint", r => r.Value.LaneXpDiffSum)
            .Sum("LaneXpDiffGames", "integer", r => r.Value.LaneXpDiffGames);
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var queueId = (int)analysisOptions.Value.QueueId;
        var batchSize = options.Value.MatchBatchSize;
        var maxPerRun = options.Value.MaxMatchesPerRun;
        var goldLeadThreshold = LaneOutcomeRules.GoldLeadThreshold;
        var aggregatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        var judgedLanes = 0;
        var rows = 0;

        // The TimelineIngested gate: the lane counters read the 15-minute snapshots, and folding a match
        // whose timeline has not arrived yet would flag it done while contributing no lane. It also keeps
        // the game counters' cohort stable; dropping it would fold every timeline-less match ever stored.
        // MatchIngestion sets TimelineIngested with the match row, so this rarely delays anything. The
        // partial index IX_matches_matchup_lead_pending keeps this selection cheap.
        var (processedMatches, batches) = await IncrementalMatchFold.RunAsync(
            dbContextFactory,
            queueId,
            m => !m.MatchupLeadAggregated && m.TimelineIngested,
            batchSize,
            maxPerRun,
            async (db, matchIds, token) =>
            {
                var written = await ProcessBatchAsync(db, matchIds, goldLeadThreshold, aggregatedAtUtc, token);
                judgedLanes += written.JudgedLanes;
                rows += written.Rows;
            },
            ct);

        return new MatchupAggregationSummary(
            processedMatches, batches, judgedLanes, rows, goldLeadThreshold);
    }

    private static async Task<WrittenRows> ProcessBatchAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        int goldLeadThreshold,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
    {
        // Every seat is loaded and the cohort tested per row (see PairFoldBatch): an off-cohort player is
        // still somebody's lane opponent.
        var batch = await PairFoldBatch.LoadAsync(db, matchIds, ct);
        var cohort = batch.Cohort;

        // Keyed per (match, participant). A game that ended before the 15-minute mark has no rows here, so
        // its lanes count in neither LaneGames nor the outcomes, while the game still counts in Games.
        var readingsAt15 = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => matchIds.Contains(s.MatchId) && s.IntervalMinute == LaneOutcomeMinute)
            .Select(s => new { s.MatchId, s.ParticipantId, s.TotalGold, s.Xp })
            .ToDictionaryAsync(s => (s.MatchId, s.ParticipantId), s => new Reading(s.TotalGold, s.Xp), ct);

        var matchups = new Dictionary<MatchupKey, MatchupAccumulator>();
        var judgedLanes = 0;

        foreach (var (matchId, patch, parts) in batch.Matches())
        {
            foreach (var self in parts)
            {
                // The asymmetry of the pairing: the (champion, position) side is a main
                // of that champion, the opponent is whoever was in that lane.
                if (!cohort.Includes(matchId, self.ParticipantId))
                {
                    continue;
                }

                var opponent = parts.FirstOrDefault(other =>
                    other.TeamPosition == self.TeamPosition && other.TeamId != self.TeamId);
                if (opponent is null)
                {
                    continue;
                }

                var key = new MatchupKey(
                    self.ChampionId, self.TeamPosition, opponent.ChampionId, patch, self.EloBracket);
                if (!matchups.TryGetValue(key, out var accumulator))
                {
                    accumulator = new MatchupAccumulator();
                    matchups[key] = accumulator;
                }

                accumulator.Games++;
                if (self.Win)
                {
                    accumulator.Wins++;
                }

                if (!readingsAt15.TryGetValue((matchId, self.ParticipantId), out var selfReading)
                    || !readingsAt15.TryGetValue((matchId, opponent.ParticipantId), out var opponentReading))
                {
                    // No 15-minute reading for one of the two: a real game, but not a lane anyone can call. Left out
                    // of the lane counters rather than guessed at.
                    continue;
                }

                accumulator.LaneGames++;
                judgedLanes++;

                var lead = selfReading.TotalGold - opponentReading.TotalGold;

                // The magnitude behind the outcome, on its own counter so rows folded without it read as "unknown
                // gap" instead of "even lane".
                accumulator.LaneGoldDiffSum += lead;
                accumulator.LaneGoldDiffGames++;

                // Gold says who bought more, XP who is bigger; their disagreement is the reading, so neither may
                // be derived from the other.
                accumulator.LaneXpDiffSum += selfReading.Xp - opponentReading.Xp;
                accumulator.LaneXpDiffGames++;

                // Shared with the API's live pass over a composition's sampled games: "the lane was won" must mean
                // one thing across the site.
                switch (LaneOutcomeRules.Judge(lead, goldLeadThreshold))
                {
                    case LaneStanding.Won:
                        accumulator.LaneWins++;
                        break;
                    case LaneStanding.Lost:
                        accumulator.LaneLosses++;
                        break;
                }
            }
        }

        await IncrementalMatchFold.CommitBatchAsync(
            db,
            matchIds,
            m => m.MatchupLeadAggregated,
            token => MatchupsUpsert.ExecuteAsync(db, matchups, aggregatedAtUtc, token),
            ct);

        return new WrittenRows(judgedLanes, matchups.Count);
    }

    private readonly record struct MatchupKey(int ChampionId, string TeamPosition, int OpponentChampionId, string Patch, string EloBracket);

    private readonly record struct WrittenRows(int JudgedLanes, int Rows);

    /// <summary>The 15-minute snapshot both gaps are measured from.</summary>
    private readonly record struct Reading(int TotalGold, int Xp);

    private sealed class MatchupAccumulator
    {
        public int Games;
        public int Wins;
        public int LaneGames;
        public int LaneWins;
        public int LaneLosses;
        public long LaneGoldDiffSum;
        public int LaneGoldDiffGames;
        public long LaneXpDiffSum;
        public int LaneXpDiffGames;
    }
}
