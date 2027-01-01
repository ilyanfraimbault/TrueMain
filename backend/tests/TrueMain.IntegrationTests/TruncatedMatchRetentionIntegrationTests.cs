using AwesomeAssertions;
using Data.Entities;
using Ingestor.Processes.Components.Retention;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class TruncatedMatchRetentionIntegrationTests(PostgresFixture fixture) : PostgresIntegrationTest(fixture)
{
    [Fact]
    public async Task PurgeAsync_FindsEveryStoredPatch_AndDropsTheUntrackedSeatsOutsideTheWindow()
    {
        // 16.9 sorts above 16.19 as a string: the window must still keep 16.19 and 16.18.
        await using (var seed = Postgres.CreateDbContext())
        {
            seed.TruncatedMatchSeats.AddRange(
                Seat("M_A", "16.9"),
                Seat("M_B", "16.17"),
                Seat("M_C", "16.18"),
                Seat("M_D", "16.19"),
                Seat("M_E", "16.19"));
            await seed.SaveChangesAsync();
        }

        var deleted = await TruncatedMatchRetention.PurgeAsync(
            new TestDbContextFactory(Postgres), retainedPatchCount: 2, trackedRetainedPatchCount: 2, CancellationToken.None);

        deleted.Should().Be(2);
        await using var db = Postgres.CreateDbContext();
        (await db.TruncatedMatchSeats.AsNoTracking().OrderBy(seat => seat.MatchId).Select(seat => seat.MatchId).ToListAsync())
            .Should().Equal("M_C", "M_D", "M_E");
    }

    [Fact]
    public async Task PurgeAsync_OnAnEmptyTable_DeletesNothing()
    {
        var deleted = await TruncatedMatchRetention.PurgeAsync(
            new TestDbContextFactory(Postgres), retainedPatchCount: 2, trackedRetainedPatchCount: 4, CancellationToken.None);

        deleted.Should().Be(0);
    }

    private static TruncatedMatchSeat Seat(string matchId, string patch)
        => new()
        {
            MatchId = matchId,
            ParticipantId = 1,
            PlatformId = "KR",
            QueueId = 420,
            Patch = patch,
            GameStartTimeUtc = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc),
            GameDurationSeconds = 1800,
            EloBracket = "MASTER",
            TeamId = 100,
            Win = true,
            ChampionId = 103,
            TeamPosition = "MIDDLE",
            SkillOrderKey = "Q-W-E",
        };
}
