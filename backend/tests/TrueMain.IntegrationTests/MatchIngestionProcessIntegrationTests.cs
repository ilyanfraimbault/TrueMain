using Core.Lol.Map;
using Core.Lol.Identifiers;
using Core.Options;
using AwesomeAssertions;
using Ingestor.Options;
using Ingestor.Processes;
using Ingestor.Processes.Components.MatchIngestion;
using Ingestor.Riot;
using Ingestor.Riot.Dto;
using Microsoft.Extensions.Logging.Abstractions;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class MatchIngestionProcessIntegrationTests : IAsyncLifetime
{
    private readonly PostgresFixture _fixture;

    public MatchIngestionProcessIntegrationTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    public async ValueTask InitializeAsync() => await _fixture.ResetDatabaseAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RunAsync_ShouldPersistRawMatchesForClaimedAccounts()
    {
        var validationService = new FakeAccountValidationService();
        var process = new MatchIngestionProcess(
            NullLogger<MatchIngestionProcess>.Instance,
            _fixture.CreateSessionFactory(),
            new FakeMatchClaimService(),
            new MatchSnapshotWriter(new FakeRiotMatchClient(), TimeProvider.System, Microsoft.Extensions.Options.Options.Create(new MainAnalysisOptions { QueueId = LolQueueId.RankedSoloDuo }), Microsoft.Extensions.Options.Options.Create(new MainActivityOptions())),
            new TimelineIngestionService(new FakeRiotMatchClient(), TimeProvider.System, NullLogger<TimelineIngestionService>.Instance),
            validationService,
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions
            {
                Platforms = ["KR"],
                BatchSize = 1,
                MatchesPerAccount = 5,
                SaveBatchSizeMatches = 10,
                ClaimLeaseMinutes = 5
            }));

        await process.RunCoreAsync(RunInput.Whole, CancellationToken.None);

        await using var verifyDb = _fixture.CreateDbContext();
        var match = verifyDb.Matches.Single(m => m.Id == "KR_200");
        var participants = verifyDb.MatchParticipants.Where(p => p.MatchId == "KR_200").OrderBy(p => p.ParticipantId).ToList();

        match.TimelineIngested.Should().BeTrue();
        participants.Should().HaveCount(2);
        participants[0].ItemEvents.Should().ContainSingle(e => e.ItemId == 6672 && e.EventType == "ITEM_PURCHASED");
        participants[0].SkillEvents.Should().ContainSingle(e => e.SkillSlot == 1);
        participants[1].ItemEvents.Should().ContainSingle(e => e.ItemId == 1055 && e.EventType == "ITEM_PURCHASED");
        participants[1].SkillEvents.Should().ContainSingle(e => e.SkillSlot == 2);
        // #1448 context fields: the values persist, and a participant the payload
        // did not measure stays NULL rather than reading as zero.
        participants[0].PhysicalDamageDealtToChampions.Should().Be(18_200);
        participants[0].MagicDamageDealtToChampions.Should().Be(2_400);
        participants[0].TrueDamageDealtToChampions.Should().Be(600);
        participants[0].TotalHeal.Should().Be(3_100);
        participants[0].TimeCCingOthers.Should().Be(27);
        participants[0].TotalTimeCCDealt.Should().Be(140);
        participants[0].TotalDamageTaken.Should().Be(19_900);
        participants[0].DamageSelfMitigated.Should().Be(12_300);
        participants[1].PhysicalDamageDealtToChampions.Should().BeNull();
        participants[1].MagicDamageDealtToChampions.Should().BeNull();
        participants[1].TotalDamageTaken.Should().BeNull();
        participants[1].DamageSelfMitigated.Should().BeNull();
        validationService.Validated.Should().ContainSingle(key => key == new Ingestor.Persistence.AccountKey("KR", "puuid-claimed-1"));
        validationService.Reverted.Should().BeEmpty();
    }

    private sealed class FakeMatchClaimService : IMatchClaimService
    {
        public Task<List<Ingestor.Persistence.AccountKey>> ClaimAsync(
            IReadOnlyCollection<string> platforms,
            int batchSize,
            double establishedMainShare,
            TimeSpan lease,
            CancellationToken ct)
            => Task.FromResult(new List<Ingestor.Persistence.AccountKey>
            {
                new("KR", "puuid-claimed-1")
            });

        public Task<ExpiredClaimRelease> ReleaseExpiredClaimsAsync(TimeSpan lease, CancellationToken ct)
            => Task.FromResult(new ExpiredClaimRelease(0, 0));

        public Task<ExpiredClaimRelease> ReleaseExpiredClaimsAsync(
            TimeSpan lease,
            IReadOnlyCollection<string> platforms,
            CancellationToken ct)
            => Task.FromResult(new ExpiredClaimRelease(0, 0));

        public Task<ExpiredClaimRelease> ReleaseOrphanedClaimsAsync(CancellationToken ct)
            => Task.FromResult(new ExpiredClaimRelease(0, 0));

        public Task<ExpiredClaimRelease> ReleaseOrphanedClaimsAsync(IReadOnlyCollection<string> platforms, CancellationToken ct)
            => Task.FromResult(new ExpiredClaimRelease(0, 0));
    }

    private sealed class FakeAccountValidationService : IAccountValidationService
    {
        public List<Ingestor.Persistence.AccountKey> Validated { get; } = [];
        public List<Ingestor.Persistence.AccountKey> Reverted { get; } = [];
        public List<Ingestor.Persistence.AccountKey> Released { get; } = [];

        public Task<bool> ValidateAsync(Ingestor.Persistence.AccountKey account, CancellationToken ct)
        {
            Validated.Add(account);
            return Task.FromResult(true);
        }

        public Task RevertAsync(Ingestor.Persistence.AccountKey account, CancellationToken ct)
        {
            Reverted.Add(account);
            return Task.CompletedTask;
        }

        public Task ReleaseUningestableAsync(Ingestor.Persistence.AccountKey account, CancellationToken ct)
        {
            Released.Add(account);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRiotMatchClient : IRiotMatchClient
    {
        public Task<List<string>> GetMatchIdsAsync(MatchIdQuery query, CancellationToken ct)
            => Task.FromResult(new List<string> { "KR_200" });

        public Task<RiotMatchDto> GetMatchAsync(string matchId, RegionalRoute region, CancellationToken ct)
        {
            return Task.FromResult(new RiotMatchDto
            {
                Metadata = new RiotMatchMetadataDto
                {
                    MatchId = matchId
                },
                Info = new RiotMatchInfoDto
                {
                    QueueId = (int)LolQueueId.RankedSoloDuo,
                    MapId = (int)LolMapId.SummonersRift,
                    GameMode = "CLASSIC",
                    GameType = "MATCHED_GAME",
                    GameStartTimestamp = new DateTimeOffset(2026, 3, 10, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                    GameDuration = 1920,
                    GameVersion = "16.4.1",
                    Participants =
                    [
                        CreateParticipant(1, "puuid-claimed-1", "claimed-player", 22, true, 4, 7, "BOTTOM", "DUO_CARRY", 6672),
                        CreateParticipant(2, "puuid-claimed-2", "enemy-player", 51, false, 4, 3, "TOP", "SOLO", 1055)
                    ]
                }
            });
        }

        public Task<MatchTimelineDto> GetTimelineAsync(string matchId, RegionalRoute region, CancellationToken ct)
        {
            return Task.FromResult(new MatchTimelineDto
            {
                Events =
                [
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 1,
                        TimestampMs = 400,
                        Type = "ITEM_PURCHASED",
                        ItemId = 6672
                    },
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 1,
                        TimestampMs = 800,
                        Type = "SKILL_LEVEL_UP",
                        SkillSlot = 1,
                        LevelUpType = "NORMAL"
                    },
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 2,
                        TimestampMs = 500,
                        Type = "ITEM_PURCHASED",
                        ItemId = 1055
                    },
                    new MatchTimelineEventDto
                    {
                        ParticipantId = 2,
                        TimestampMs = 900,
                        Type = "SKILL_LEVEL_UP",
                        SkillSlot = 2,
                        LevelUpType = "NORMAL"
                    }
                ]
            });
        }

        private static RiotParticipantDto CreateParticipant(
            int participantId,
            string puuid,
            string summonerName,
            int championId,
            bool win,
            int summoner1Id,
            int summoner2Id,
            string lane,
            string role,
            int firstItem)
        {
            return new RiotParticipantDto
            {
                ParticipantId = participantId,
                Puuid = puuid,
                SummonerName = summonerName,
                SummonerLevel = participantId == 1 ? 250 : 180,
                ChampionId = championId,
                TeamId = participantId == 1 ? 100 : 200,
                TeamPosition = lane,
                IndividualPosition = lane,
                Lane = lane,
                Role = role,
                Win = win,
                Kills = participantId == 1 ? 8 : 3,
                Deaths = participantId == 1 ? 2 : 6,
                Assists = participantId == 1 ? 10 : 4,
                GoldEarned = participantId == 1 ? 14500 : 9800,
                TotalMinionsKilled = participantId == 1 ? 220 : 156,
                NeutralMinionsKilled = participantId == 1 ? 12 : 4,
                ChampLevel = participantId == 1 ? 16 : 14,
                PhysicalDamageDealtToChampions = participantId == 1 ? 18_200 : null,
                MagicDamageDealtToChampions = participantId == 1 ? 2_400 : null,
                TrueDamageDealtToChampions = participantId == 1 ? 600 : null,
                TotalHeal = participantId == 1 ? 3_100 : null,
                TotalHealsOnTeammates = participantId == 1 ? 0 : null,
                TotalDamageShieldedOnTeammates = participantId == 1 ? 0 : null,
                TimeCCingOthers = participantId == 1 ? 27 : null,
                TotalTimeCCDealt = participantId == 1 ? 140 : null,
                TotalDamageTaken = participantId == 1 ? 19_900 : null,
                DamageSelfMitigated = participantId == 1 ? 12_300 : null,
                Item0 = firstItem,
                Item1 = participantId == 1 ? 3006 : 3047,
                Item2 = participantId == 1 ? 3085 : 3158,
                Item3 = participantId == 1 ? 3031 : 3071,
                Item4 = participantId == 1 ? 3036 : 3111,
                Item5 = participantId == 1 ? 3094 : 3068,
                Item6 = 3363,
                Summoner1Id = summoner1Id,
                Summoner2Id = summoner2Id,
                Perks = new RiotPerksDto
                {
                    StatPerks = new RiotStatPerksDto
                    {
                        Defense = participantId == 1 ? 5001 : 5002,
                        Flex = participantId == 1 ? 5008 : 5003,
                        Offense = participantId == 1 ? 5005 : 5007
                    },
                    Styles =
                    [
                        new RiotPerkStyleDto
                        {
                            Style = participantId == 1 ? 8000 : 8400,
                            Description = "primaryStyle",
                            Selections =
                            [
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 8005 : 8439 },
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 9111 : 8446 },
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 9104 : 8429 },
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 8014 : 8451 }
                            ]
                        },
                        new RiotPerkStyleDto
                        {
                            Style = participantId == 1 ? 8100 : 8300,
                            Description = "subStyle",
                            Selections =
                            [
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 8139 : 8345 },
                                new RiotPerkSelectionDto { Perk = participantId == 1 ? 8135 : 8347 }
                            ]
                        }
                    ]
                }
            };
        }
    }
}
