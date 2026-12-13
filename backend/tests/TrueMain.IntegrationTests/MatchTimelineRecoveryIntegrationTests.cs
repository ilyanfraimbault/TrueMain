using System.Text.Json;
using Core.Lol.Map;
using Core.Lol.Identifiers;
using Data.Entities;
using Ingestor.Persistence;
using AwesomeAssertions;
using Ingestor.Processes.Components.MatchIngestion;
using Ingestor.Riot;
using Ingestor.Riot.Dto;
using Microsoft.Extensions.Logging.Abstractions;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class MatchTimelineRecoveryIntegrationTests(PostgresFixture fixture) : PostgresIntegrationTest(fixture)
{
    /// <summary>
    /// The two phases the process runs back to back: download outside the transaction,
    /// then write (#1229).
    /// </summary>
    private static async Task<int> IngestTimelinesAsync(
        TimelineIngestionService service,
        IDataSession session,
        RegionalRoute region,
        IReadOnlyCollection<string> allMatchIds,
        IReadOnlyCollection<string> newMatchIds,
        int saveBatchSize,
        CancellationToken ct)
    {
        var plan = await service.PrepareAsync(session, region, allMatchIds, newMatchIds, ct);
        return await service.WriteAsync(session, plan, saveBatchSize, ct);
    }

    [Fact]
    public async Task TimelineIngestionService_ShouldRepairPendingTimelineAndMarkMatchAsIngested()
    {
        const string matchId = "KR_100";

        await SeedPendingMatchAsync(matchId);

        await using var db = Postgres.CreateDbContext();
        await using var session = new DataSession(db);
        var service = new TimelineIngestionService(new FakeRiotMatchClient(), TimeProvider.System, NullLogger<TimelineIngestionService>.Instance);

        var updated = await IngestTimelinesAsync(
            service,
            session,
            RegionalRoute.Asia,
            new[] { matchId },
            Array.Empty<string>(),
            saveBatchSize: 10,
            CancellationToken.None);

        updated.Should().Be(1);

        await using var verifyDb = Postgres.CreateDbContext();
        var participant = verifyDb.MatchParticipants.Single(p => p.MatchId == matchId && p.ParticipantId == 1);
        participant.ItemEvents.Should().ContainSingle();
        participant.SkillEvents.Should().ContainSingle();
        participant.ItemEvents[0].ItemId.Should().Be(1055);
        participant.ItemEvents[0].EventType.Should().Be("ITEM_PURCHASED");

        var match = verifyDb.Matches.Single(m => m.Id == matchId);
        match.TimelineIngested.Should().BeTrue();
    }

    [Fact]
    public async Task TimelineIngestionService_ShouldIsolateATruncatedTimelineAndKeepIngestingTheRest()
    {
        const string truncatedMatchId = "KR_200";
        const string healthyMatchId = "KR_201";

        await SeedPendingMatchAsync(truncatedMatchId);
        await SeedPendingMatchAsync(healthyMatchId);

        await using var db = Postgres.CreateDbContext();
        await using var session = new DataSession(db);
        var service = new TimelineIngestionService(
            new FakeRiotMatchClient(truncatedMatchIds: [truncatedMatchId]),
            TimeProvider.System,
            NullLogger<TimelineIngestionService>.Instance);

        var updated = await IngestTimelinesAsync(
            service,
            session,
            RegionalRoute.Asia,
            new[] { truncatedMatchId, healthyMatchId },
            Array.Empty<string>(),
            saveBatchSize: 10,
            CancellationToken.None);

        updated.Should().Be(1);

        await using var verifyDb = Postgres.CreateDbContext();
        // The healthy match commits — the bad payload no longer takes it down with it.
        verifyDb.Matches.Single(m => m.Id == healthyMatchId).TimelineIngested.Should().BeTrue();
        // The truncated one stays pending so a later run re-fetches it.
        verifyDb.Matches.Single(m => m.Id == truncatedMatchId).TimelineIngested.Should().BeFalse();
    }

    private async Task SeedPendingMatchAsync(string matchId)
    {
        await using var db = Postgres.CreateDbContext();
        var now = DateTime.UtcNow;

        db.Matches.Add(new MatchBuilder()
            .WithId(matchId)
            .WithGameStartTimeUtc(now)
            .WithGameVersion("14.1.1")
            .WithCreatedAtUtc(now)
            .WithTimelineIngested(false)
            .Build());

        db.MatchParticipants.Add(new MatchParticipantBuilder()
            .WithMatchId(matchId)
            .WithPuuid("puuid-1")
            .WithSummonerName("player-1")
            .WithChampionId(10)
            .WithPosition("TOP")
            .WithGoldEarned(1000)
            .WithNeutralMinionsKilled(10)
            .WithItems(1055)
            .WithRoleBoundItem(null)
            .WithStatPerks(5001, 5008, 5005)
            .WithPerkStyles(8000, 8100)
            .WithSummonerSpells(4, 12)
            .WithItemEvents([])
            .WithSkillEvents([])
            .Build());

        await db.SaveChangesAsync();
    }

    private sealed class FakeRiotMatchClient(params string[] truncatedMatchIds) : IRiotMatchClient
    {
        public Task<RiotMatchDto> GetMatchAsync(string matchId, RegionalRoute region, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<List<string>> GetMatchIdsAsync(MatchIdQuery query, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<MatchTimelineDto> GetTimelineAsync(string matchId, RegionalRoute region, CancellationToken ct)
        {
            // Mirrors what a body cut short mid-stream surfaces as: the response was
            // a 200, so the resilience handler let it through and System.Text.Json
            // blows up while reading.
            if (truncatedMatchIds.Contains(matchId, StringComparer.Ordinal))
            {
                throw new JsonException("Expected a value, but instead reached end of data.");
            }

            return Task.FromResult(new MatchTimelineDto
            {
                Events =
                [
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 1,
                        TimestampMs = 500,
                        Type = "ITEM_PURCHASED",
                        ItemId = 1055
                    },
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 1,
                        TimestampMs = 1000,
                        Type = "SKILL_LEVEL_UP",
                        SkillSlot = 1,
                        LevelUpType = "NORMAL"
                    }
                ]
            });
        }
    }
}
