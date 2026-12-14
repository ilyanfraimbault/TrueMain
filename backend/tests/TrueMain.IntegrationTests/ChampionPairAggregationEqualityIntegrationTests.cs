using AwesomeAssertions;
using Core.Lol.Map;
using Core.Options;
using Data.Entities;
using Ingestor.Options;
using Ingestor.Processes;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.IntegrationTests;

/// <summary>
/// Pins the pair pass to what the separate synergy and opposing-pair folds stored on the same
/// corpus: the rows <see cref="ChampionPairCorpus.Expected"/> derives, whatever the batching, and
/// across the matches one side had already folded when the two passes were merged.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class ChampionPairAggregationEqualityIntegrationTests(PostgresFixture fixture) : PostgresIntegrationTest(fixture)
{
    private const int CorpusMatches = 400;

    [Theory]
    [InlineData(7, 0)]
    [InlineData(500, 0)]
    [InlineData(25, 60)]
    public async Task OnePass_StoresTheRowsOfTheSeparateFolds(int batchSize, int maxPerRun)
    {
        var corpus = await SeedAsync();

        await DrainAsync(batchSize, maxPerRun);

        await using var db = Postgres.CreateDbContext();
        ShouldMatch(ChampionPairCorpus.Stored(db), corpus.Expected());
    }

    /// <summary>
    /// What the two separate folds stored on this corpus, measured on them before the merge: the
    /// row count, games and wins of each table. A change to the corpus moves these on purpose.
    /// </summary>
    [Fact]
    public async Task OnePass_MatchesTheTotalsTheSeparateFoldsStored()
    {
        await SeedAsync();

        await DrainAsync(batchSize: 13, maxPerRun: 0);

        await using var db = Postgres.CreateDbContext();
        var stored = ChampionPairCorpus.Stored(db);

        Totals(stored.Synergies.Select(r => (r.Games, r.Wins))).Should().Be((1213, 1255, 631));
        Totals(stored.SynergyBaselines.Select(r => (r.Games, r.Wins))).Should().Be((716, 1581, 794));
        Totals(stored.Opponents.Select(r => (r.Games, r.Wins))).Should().Be((1537, 1596, 791));
        Totals(stored.OpponentBaselines.Select(r => (r.Games, r.Wins))).Should().Be((743, 1922, 954));
    }

    [Fact]
    public async Task OnePass_FoldsOnlyTheSideAMatchHasNotFoldedYet()
    {
        var corpus = await SeedAsync();
        var matches = corpus.Matches.Select(m => m.Id).Order(StringComparer.Ordinal).ToList();
        var synergyFolded = matches.Take(150).ToHashSet(StringComparer.Ordinal);
        var opponentFolded = matches.Skip(100).Take(150).ToHashSet(StringComparer.Ordinal);

        // The state the separate folds can leave behind: some matches folded on one side only,
        // their rows already written and their flag set.
        await using (var db = Postgres.CreateDbContext())
        {
            var synergies = corpus.Expected(m => synergyFolded.Contains(m.Id));
            var opponents = corpus.Expected(m => opponentFolded.Contains(m.Id));
            var now = DateTime.UtcNow;
            db.ChampionSynergyStats.AddRange(synergies.Synergies.Select(r => new ChampionSynergyStat
            {
                ChampionId = r.ChampionId,
                TeamPosition = r.TeamPosition,
                PartnerChampionId = r.PartnerChampionId,
                PartnerPosition = r.PartnerPosition,
                Patch = r.Patch,
                EloBracket = r.EloBracket,
                Games = r.Games,
                Wins = r.Wins,
                AggregatedAtUtc = now
            }));
            db.ChampionSynergyBaselineStats.AddRange(synergies.SynergyBaselines.Select(r => new ChampionSynergyBaselineStat
            {
                ChampionId = r.ChampionId,
                TeamPosition = r.TeamPosition,
                Side = r.Side,
                Patch = r.Patch,
                EloBracket = r.EloBracket,
                Games = r.Games,
                Wins = r.Wins,
                AggregatedAtUtc = now
            }));
            db.ChampionOpponentStats.AddRange(opponents.Opponents.Select(r => new ChampionOpponentStat
            {
                ChampionId = r.ChampionId,
                TeamPosition = r.TeamPosition,
                OpponentChampionId = r.PartnerChampionId,
                OpponentPosition = r.PartnerPosition,
                Patch = r.Patch,
                EloBracket = r.EloBracket,
                Games = r.Games,
                Wins = r.Wins,
                AggregatedAtUtc = now
            }));
            db.ChampionOpponentBaselineStats.AddRange(opponents.OpponentBaselines.Select(r => new ChampionOpponentBaselineStat
            {
                ChampionId = r.ChampionId,
                TeamPosition = r.TeamPosition,
                Side = r.Side,
                Patch = r.Patch,
                EloBracket = r.EloBracket,
                Games = r.Games,
                Wins = r.Wins,
                AggregatedAtUtc = now
            }));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);

            await db.Matches.Where(m => synergyFolded.Contains(m.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.SynergyAggregated, true), TestContext.Current.CancellationToken);
            await db.Matches.Where(m => opponentFolded.Contains(m.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.OpponentAggregated, true), TestContext.Current.CancellationToken);
        }

        var summary = await DrainAsync(batchSize: 9, maxPerRun: 0);

        summary.Matches.Should().Be(CorpusMatches - 50, "the 50 matches both sides had folded are not pending");

        await using var check = Postgres.CreateDbContext();
        ShouldMatch(ChampionPairCorpus.Stored(check), corpus.Expected());
        (await check.Matches.CountAsync(m => !m.SynergyAggregated || !m.OpponentAggregated, TestContext.Current.CancellationToken))
            .Should().Be(0);
    }

    private async Task<ChampionPairCorpus> SeedAsync()
    {
        var corpus = ChampionPairCorpus.Build(CorpusMatches);
        await using var db = Postgres.CreateDbContext();
        corpus.AddTo(db);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return corpus;
    }

    private async Task<PairAggregationSummary> DrainAsync(int batchSize, int maxPerRun)
    {
        var process = new ChampionPairAggregationProcess(
            Microsoft.Extensions.Options.Options.Create(new MainAnalysisOptions { QueueId = LolQueueId.RankedSoloDuo }),
            Microsoft.Extensions.Options.Options.Create(new PairAggregationOptions { MatchBatchSize = batchSize, MaxMatchesPerRun = maxPerRun }),
            new TestDbContextFactory(Postgres),
            TimeProvider.System);

        // A capped run leaves the rest for the next ones, as the scheduled lane does.
        var first = (PairAggregationSummary)(await process.RunCoreAsync(RunInput.Whole, CancellationToken.None))!;
        var folded = first.Matches;
        while (maxPerRun > 0 && folded > 0)
        {
            folded = ((PairAggregationSummary)(await process.RunCoreAsync(RunInput.Whole, CancellationToken.None))!).Matches;
        }

        return first;
    }

    private static void ShouldMatch(PairTables stored, PairTables expected)
    {
        stored.Synergies.Should().Equal(expected.Synergies);
        stored.SynergyBaselines.Should().Equal(expected.SynergyBaselines);
        stored.Opponents.Should().Equal(expected.Opponents);
        stored.OpponentBaselines.Should().Equal(expected.OpponentBaselines);
    }

    private static (int Rows, int Games, int Wins) Totals(IEnumerable<(int Games, int Wins)> rows)
    {
        var list = rows.ToList();
        return (list.Count, list.Sum(r => r.Games), list.Sum(r => r.Wins));
    }
}
