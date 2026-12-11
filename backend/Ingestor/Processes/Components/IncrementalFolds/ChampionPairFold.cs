using System.Linq.Expressions;
using Data;
using Data.Aggregation;
using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes.Components.IncrementalFolds;

/// <summary>The grain of a champion-pair row: the tracked seat, the paired seat, patch and the tracked seat's band.</summary>
internal readonly record struct ChampionPairKey(
    int ChampionId,
    string TeamPosition,
    int PartnerChampionId,
    string PartnerPosition,
    string Patch,
    string EloBracket);

/// <summary>The grain of a champion-pair baseline row: one seat, its side, patch and the tracked seat's band.</summary>
internal readonly record struct ChampionPairBaselineKey(
    int ChampionId,
    string TeamPosition,
    string Side,
    string Patch,
    string EloBracket);

/// <summary>The games and wins of one pair or baseline row, both counting the tracked player's result.</summary>
internal sealed class PairCounter
{
    public int Games;
    public int Wins;
}

/// <summary>What one run of a champion-pair fold folded and wrote.</summary>
internal readonly record struct ChampionPairFoldResult(int Matches, int Batches, int PairRows, int BaselineRows);

/// <summary>
/// The fold behind the two champion-pair aggregates — same-team synergy (#922) and opposing
/// pairs (#1713). Each folds every pending match once, gated by its own flag, into additive pair
/// rows and the baselines the pair metric is measured against.
/// </summary>
/// <remarks>
/// The tracked side is the shared <see cref="ChampionCohort"/> — a main of the champion they are
/// playing, in a game that is not a remake (#1365); the paired side is whoever sat in the seats
/// <c>isPartner</c> picks, main or not. A <c>SELF</c> baseline row counts the tracked seat and a
/// partner-side row each paired seat. Pair and baseline rows are both keyed on the tracked
/// player's elo band, never the partner's: the whole slice is "what a tracked player at this rank
/// experienced", so a rank-filtered read selects the same games on the pair table and on the
/// baseline it divides by.
/// </remarks>
/// <param name="flag">The match flag that marks the fold done for a match.</param>
/// <param name="isPartner">Whether the second seat is paired with the first, the tracked one.</param>
/// <param name="selfSide">The baseline side the tracked seat is counted under.</param>
/// <param name="partnerSide">The baseline side a paired seat is counted under.</param>
/// <param name="pairs">The pair table's upsert.</param>
/// <param name="baselines">The baseline table's upsert.</param>
internal sealed class ChampionPairFold(
    Expression<Func<Match, bool>> flag,
    Func<FoldParticipant, FoldParticipant, bool> isPartner,
    string selfSide,
    string partnerSide,
    AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> pairs,
    AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> baselines)
{
    private readonly Expression<Func<Match, bool>> _pending =
        Expression.Lambda<Func<Match, bool>>(Expression.Not(flag.Body), flag.Parameters);

    /// <summary>
    /// The pair table's upsert: the tracked seat, the paired seat under
    /// <c>{partnerPrefix}ChampionId</c> / <c>{partnerPrefix}Position</c>, patch and band.
    /// </summary>
    public static AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> PairsUpsert(
        string table,
        string partnerPrefix,
        string eloBracketColumn)
        => new AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>>(table)
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("TeamPosition", "text", r => r.Key.TeamPosition)
            .Key(partnerPrefix + "ChampionId", "integer", r => r.Key.PartnerChampionId)
            .Key(partnerPrefix + "Position", "text", r => r.Key.PartnerPosition)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key(eloBracketColumn, "text", r => r.Key.EloBracket)
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins);

    /// <summary>The baseline table's upsert: one seat, its side, patch and band.</summary>
    public static AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> BaselinesUpsert(
        string table,
        string eloBracketColumn)
        => new AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>>(table)
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("TeamPosition", "text", r => r.Key.TeamPosition)
            .Key("Side", "text", r => r.Key.Side)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key(eloBracketColumn, "text", r => r.Key.EloBracket)
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins);

    /// <summary>
    /// Drains the pending matches of <paramref name="queueId"/>. The flag's partial pending index
    /// keeps the selection an index scan over the tail ingested since the previous run.
    /// </summary>
    public async Task<ChampionPairFoldResult> RunAsync(
        IDbContextFactory<TrueMainDbContext> dbContextFactory,
        int queueId,
        int batchSize,
        int maxPerRun,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
    {
        var pairRows = 0;
        var baselineRows = 0;

        var (matches, batches) = await IncrementalMatchFold.RunAsync(
            dbContextFactory,
            queueId,
            _pending,
            batchSize,
            maxPerRun,
            async (db, matchIds, token) =>
            {
                var (pairCount, baselineCount) = await FoldBatchAsync(db, matchIds, aggregatedAtUtc, token);
                pairRows += pairCount;
                baselineRows += baselineCount;
            },
            ct);

        return new ChampionPairFoldResult(matches, batches, pairRows, baselineRows);
    }

    private async Task<(int PairRows, int BaselineRows)> FoldBatchAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
    {
        var batch = await PairFoldBatch.LoadAsync(db, matchIds, ct);
        var (pairCounts, baselineCounts) = Fold(batch);

        await IncrementalMatchFold.CommitBatchAsync(
            db,
            matchIds,
            flag,
            async token =>
            {
                await pairs.ExecuteAsync(db, pairCounts, aggregatedAtUtc, token);
                await baselines.ExecuteAsync(db, baselineCounts, aggregatedAtUtc, token);
            },
            ct);

        return (pairCounts.Count, baselineCounts.Count);
    }

    private (Dictionary<ChampionPairKey, PairCounter> Pairs, Dictionary<ChampionPairBaselineKey, PairCounter> Baselines) Fold(
        PairFoldBatch batch)
    {
        var pairCounts = new Dictionary<ChampionPairKey, PairCounter>();
        var baselineCounts = new Dictionary<ChampionPairBaselineKey, PairCounter>();

        foreach (var (matchId, patch, seats) in batch.Matches())
        {
            foreach (var self in seats)
            {
                // The queried side, and only it. The partner rows are emitted from this seat, so
                // the partner side keeps taking whoever shared the game.
                if (!batch.Cohort.Includes(matchId, self.ParticipantId))
                {
                    continue;
                }

                Add(baselineCounts, new ChampionPairBaselineKey(self.ChampionId, self.TeamPosition, selfSide, patch, self.EloBracket), self.Win);

                foreach (var partner in seats)
                {
                    if (!isPartner(self, partner))
                    {
                        continue;
                    }

                    Add(
                        pairCounts,
                        new ChampionPairKey(self.ChampionId, self.TeamPosition, partner.ChampionId, partner.TeamPosition, patch, self.EloBracket),
                        self.Win);
                    Add(
                        baselineCounts,
                        new ChampionPairBaselineKey(partner.ChampionId, partner.TeamPosition, partnerSide, patch, self.EloBracket),
                        self.Win);
                }
            }
        }

        return (pairCounts, baselineCounts);
    }

    private static void Add<TKey>(Dictionary<TKey, PairCounter> target, TKey key, bool win)
        where TKey : notnull
    {
        if (!target.TryGetValue(key, out var counter))
        {
            counter = new PairCounter();
            target[key] = counter;
        }

        counter.Games++;
        if (win)
        {
            counter.Wins++;
        }
    }
}
