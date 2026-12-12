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

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class MatchTimelineRecoveryIntegrationTests : IAsyncLifetime
{
    private readonly PostgresFixture _fixture;

    public MatchTimelineRecoveryIntegrationTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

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

    public async ValueTask InitializeAsync() => await _fixture.ResetDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TimelineIngestionService_ShouldRepairPendingTimelineAndMarkMatchAsIngested()
    {
        const string matchId = "KR_100";

        await SeedPendingMatchAsync(matchId);

        await using var db = _fixture.CreateDbContext();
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

        await using var verifyDb = _fixture.CreateDbContext();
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

        await using var db = _fixture.CreateDbContext();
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

        await using var verifyDb = _fixture.CreateDbContext();
        // The healthy match commits — the bad payload no longer takes it down with it.
        verifyDb.Matches.Single(m => m.Id == healthyMatchId).TimelineIngested.Should().BeTrue();
        // The truncated one stays pending so a later run re-fetches it.
        verifyDb.Matches.Single(m => m.Id == truncatedMatchId).TimelineIngested.Should().BeFalse();
    }

    private async Task SeedPendingMatchAsync(string matchId)
    {
        await using var db = _fixture.CreateDbContext();
        var now = DateTime.UtcNow;

        db.Matches.Add(new Match
        {
            Id = matchId,
            PlatformId = "KR",
            QueueId = (int)LolQueueId.RankedSoloDuo,
            MapId = (int)LolMapId.SummonersRift,
            GameMode = "CLASSIC",
            GameType = "MATCHED_GAME",
            GameStartTimeUtc = now,
            GameDurationSeconds = 1800,
            GameVersion = "14.1.1",
            CreatedAtUtc = now,
            TimelineIngested = false
        });

        db.MatchParticipants.Add(new MatchParticipant
        {
            MatchId = matchId,
            ParticipantId = 1,
            Puuid = "puuid-1",
            SummonerName = "player-1",
            SummonerLevel = 100,
            ChampionId = 10,
            TeamId = 100,
            TeamPosition = "TOP",
            IndividualPosition = "TOP",
            Lane = "TOP",
            Role = "SOLO",
            Win = true,
            Kills = 1,
            Deaths = 1,
            Assists = 1,
            GoldEarned = 1000,
            TotalMinionsKilled = 100,
            NeutralMinionsKilled = 10,
            ChampLevel = 14,
            Item0 = 1055,
            Item1 = 0,
            Item2 = 0,
            Item3 = 0,
            Item4 = 0,
            Item5 = 0,
            Item6 = 3363,
            TrinketItemId = 3363,
            PerksDefense = 5001,
            PerksFlex = 5008,
            PerksOffense = 5005,
            PrimaryStyleId = 8000,
            SubStyleId = 8100,
            Summoner1Id = 4,
            Summoner2Id = 12,
            ItemEvents = [],
            SkillEvents = []
        });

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
