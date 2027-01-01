using AwesomeAssertions;
using Data.Entities;
using TrueMain.Services.Ops.Health;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class LatestMatchPerPlatformIntegrationTests(PostgresFixture fixture) : PostgresIntegrationTest(fixture)
{
    private const int RankedQueue = 420;
    private const int AramQueue = 450;

    [Fact]
    public async Task ReadAsync_TakesEachPlatformsNewestMatchOfTheQueue()
    {
        var start = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        await using (var seed = Postgres.CreateDbContext())
        {
            seed.Matches.AddRange(
                Match("KR_1", "KR", RankedQueue, start, "16.3.1"),
                Match("KR_2", "KR", RankedQueue, start.AddHours(1), "16.4.2"),
                Match("KR_3", "KR", AramQueue, start.AddHours(2), "16.5.1"),
                Match("EUW1_1", "EUW1", RankedQueue, start, "16.4.1"),
                Match("EUW1_2", "EUW1", RankedQueue, start, "16.4.7"),
                Match("NA1_1", "NA1", AramQueue, start, "16.4.1"));
            await seed.SaveChangesAsync();
        }

        await using var db = Postgres.CreateDbContext();
        var rows = await LatestMatchPerPlatform.ReadAsync(db, RankedQueue, CancellationToken.None);

        // The ARAM-only platform is omitted, the newer ARAM match on KR does not count, and the
        // EUW1 tie on the start time keeps the highest match id.
        rows.Should().Equal(
            new LatestMatchRow("EUW1", start, "16.4.7"),
            new LatestMatchRow("KR", start.AddHours(1), "16.4.2"));
    }

    [Fact]
    public async Task ReadAsync_AnswersNothingOnAnEmptyTable()
    {
        await using var db = Postgres.CreateDbContext();

        var rows = await LatestMatchPerPlatform.ReadAsync(db, RankedQueue, CancellationToken.None);

        rows.Should().BeEmpty();
    }

    private static Match Match(string id, string platformId, int queueId, DateTime start, string gameVersion)
        => new MatchBuilder()
            .WithId(id)
            .WithPlatformId(platformId)
            .WithQueueId(queueId)
            .WithGameStartTimeUtc(start)
            .WithGameVersion(gameVersion)
            .Build();
}
