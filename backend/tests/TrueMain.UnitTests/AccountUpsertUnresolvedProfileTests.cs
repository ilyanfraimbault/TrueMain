using AwesomeAssertions;
using Core.Lol.Identifiers;
using Data.Entities;
using Ingestor.Persistence;
using Ingestor.Processes.Components.Discovery;
using Ingestor.Riot.Dto;
using NSubstitute;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.UnitTests;

/// <summary>
/// When discovery skips summoner-v4 the "summoner" it hands the upsert is a PUUID lifted
/// from the ladder entry, not a response. Writing it as one would erase the cosmetics and, worse,
/// re-stamp LastProfileSyncAtUtc — the freshness gate would then keep the row fresh for ever off
/// a call that never happened.
/// </summary>
public sealed class AccountUpsertUnresolvedProfileTests
{
    private static readonly DateTime NowUtc = new(2026, 9, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task UpsertAsync_WithAnUnresolvedProfile_LeavesTheCosmeticsAndTheSyncStampAlone()
    {
        var lastSync = NowUtc.AddDays(-2);
        var existing = new RiotAccountBuilder()
            .WithPuuid("puuid-a")
            .WithPlatformId("KR")
            .WithSummonerId("summoner-a")
            .WithProfileIconId(23)
            .WithSummonerLevel(201)
            .WithUpdatedAtUtc(NowUtc.AddDays(-2))
            .WithLastProfileSyncAtUtc(lastSync)
            .Build();

        var result = await new AccountUpsertService().UpsertAsync(
            BuildSession(existing),
            PlatformId.Parse("KR").Route,
            new RiotSummonerDto { Puuid = "puuid-a" },
            NowUtc,
            CancellationToken.None,
            profileResolved: false);

        result.IsNew.Should().BeFalse();
        existing.SummonerId.Should().Be("summoner-a");
        existing.ProfileIconId.Should().Be(23);
        existing.SummonerLevel.Should().Be(201);
        existing.LastProfileSyncAtUtc.Should().Be(lastSync);
        existing.UpdatedAtUtc.Should().Be(NowUtc, "the row was still seen on the ladder this run");
    }

    [Fact]
    public async Task UpsertAsync_WithAResolvedProfile_StillWritesTheCosmetics()
    {
        var existing = new RiotAccountBuilder()
            .WithPuuid("puuid-a")
            .WithPlatformId("KR")
            .WithSummonerId("old-summoner")
            .WithProfileIconId(1)
            .WithSummonerLevel(30)
            .WithLastProfileSyncAtUtc(NowUtc.AddDays(-30))
            .Build();

        await new AccountUpsertService().UpsertAsync(
            BuildSession(existing),
            PlatformId.Parse("KR").Route,
            new RiotSummonerDto { Id = "new-summoner", Puuid = "puuid-a", ProfileIconId = 42, SummonerLevel = 300 },
            NowUtc,
            CancellationToken.None);

        existing.SummonerId.Should().Be("new-summoner");
        existing.ProfileIconId.Should().Be(42);
        existing.SummonerLevel.Should().Be(300);
        existing.LastProfileSyncAtUtc.Should().Be(NowUtc);
    }

    private static IDataSession BuildSession(RiotAccount existing)
    {
        var accounts = Substitute.For<IRiotAccountRepository>();
        accounts.GetByPuuidAsync(existing.Puuid, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<RiotAccount?>(existing));

        var session = Substitute.For<IDataSession>();
        session.RiotAccounts.Returns(accounts);
        return session;
    }
}
