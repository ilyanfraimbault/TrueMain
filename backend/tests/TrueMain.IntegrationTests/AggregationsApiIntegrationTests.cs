using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Core.Lol.Map;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Observability.Ops;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class AggregationsApiIntegrationTests(PostgresFixture fixture, MongoFixture mongo) : PostgresMongoIntegrationTest(fixture, mongo)
{
    [Fact]
    public async Task GetAggregationsAsync_ShouldReturnFamiliesRunsAndBacklog()
    {
        await SeedAggregationsAsync();

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        var response = await client.GetAsync("/ops/stats/aggregations");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.GetProperty("queueId").GetInt32().Should().Be(420);

        var families = root.GetProperty("families").EnumerateArray().ToList();
        families.Select(family => family.GetProperty("key").GetString())
            .Should().BeEquivalentTo(
                ["builds", "matchups", "synergies", "mains"],
                options => options.WithStrictOrdering());

        root.GetProperty("measuredAtUtc").ValueKind.Should().Be(JsonValueKind.String);

        // Row counts are planner estimates: every family lists its tables, each with
        // a non-negative estimate, and the family total is their sum. The exact value
        // depends on when the statistics last caught up, so it is not asserted.
        foreach (var family in families)
        {
            var tables = family.GetProperty("tables").EnumerateArray().ToList();
            tables.Should().NotBeEmpty();
            tables.Should().AllSatisfy(table => table.GetProperty("rowEstimate").GetInt64().Should().BeGreaterThanOrEqualTo(0));
            family.GetProperty("totalRowEstimate").GetInt64()
                .Should().Be(tables.Sum(table => table.GetProperty("rowEstimate").GetInt64()));
            family.TryGetProperty("distinctPatches", out _).Should().BeFalse();
            family.TryGetProperty("lastAggregatedAtUtc", out _).Should().BeFalse();
        }

        // Builds: two champions across two scopes.
        var builds = families.Single(family => family.GetProperty("key").GetString() == "builds");
        builds.GetProperty("processName").GetString().Should().Be("ChampionPatternAggregation");
        builds.GetProperty("distinctChampions").GetInt32().Should().Be(2);
        builds.GetProperty("tables").EnumerateArray()
            .Select(table => table.GetProperty("table").GetString())
            .Should().BeEquivalentTo(["champion_aggregate_scopes", "champion_aggregate_patterns"]);

        // Matchups: the latest run failed but an older one succeeded — the run
        // rollup must expose both, plus the success run's summary payload. Champion 22
        // holds two rows, so the skip scan must count it once.
        var matchups = families.Single(family => family.GetProperty("key").GetString() == "matchups");
        matchups.GetProperty("distinctChampions").GetInt32().Should().Be(2);
        var matchupsRun = matchups.GetProperty("lastRun");
        matchupsRun.ValueKind.Should().Be(JsonValueKind.Object);
        matchupsRun.GetProperty("status").GetString().Should().Be("Failed", "a run status is spelled as /ops/process-runs spells it");
        matchupsRun.GetProperty("lastSuccessAtUtc").ValueKind.Should().Be(JsonValueKind.String);
        matchupsRun.GetProperty("lastSuccessSummary").GetProperty("matchupRows").GetInt32().Should().Be(3);

        // Synergies: nothing folded yet — the skip scan over an empty table counts zero.
        var synergies = families.Single(family => family.GetProperty("key").GetString() == "synergies");
        synergies.GetProperty("distinctChampions").GetInt32().Should().Be(0);

        // Mains: champions with an active main — the same champion on two platforms counts
        // once, and a non-main row does not count.
        var mains = families.Single(family => family.GetProperty("key").GetString() == "mains");
        mains.GetProperty("distinctChampions").GetInt32().Should().Be(1);
        // MainAnalysis never ran in this seed.
        mains.GetProperty("lastRun").ValueKind.Should().Be(JsonValueKind.Null);

        // Backlog: two soloq matches await synergy folding; the non-soloq match is
        // excluded entirely. One tracked participant misses its elo bracket (the
        // untracked one doesn't count).
        var backlog = root.GetProperty("backlog");
        backlog.GetProperty("pendingSynergyMatches").GetInt64().Should().Be(2);
        backlog.GetProperty("pendingEloBracketParticipants").GetInt64().Should().Be(1);
    }

    [Fact]
    public async Task GetAggregationsAsync_ShouldEstimateRowsFromTheCatalog_WhenTheStatisticsWereReset()
    {
        await SeedAggregationsAsync();

        // Crash recovery discards the cumulative statistics; pg_stat_reset is the same loss on
        // demand. The row written afterwards is all n_live_tup would count, while the catalog
        // still holds the density the ANALYZE measured over the three seeded rows.
        await using (var db = Postgres.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("ANALYZE champion_matchup_stats");
            await db.Database.ExecuteSqlRawAsync("SELECT pg_stat_reset()");
            db.ChampionMatchupStats.Add(BuildMatchup(championId: 64, opponent: 99, patch: "16.5", DateTime.UtcNow));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_stat_force_next_flush()");
        }

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        var response = await client.GetAsync("/ops/stats/aggregations");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var estimates = document.RootElement.GetProperty("families").EnumerateArray()
            .SelectMany(family => family.GetProperty("tables").EnumerateArray())
            .ToDictionary(
                table => table.GetProperty("table").GetString()!,
                table => table.GetProperty("rowEstimate").GetInt64());

        // Three rows per page, times the one page the table still holds.
        estimates["champion_matchup_stats"].Should().Be(3);
        // Emptied by the fixture's TRUNCATE and never refilled: an empty file reads as zero rows.
        estimates["champion_synergy_stats"].Should().Be(0);
        estimates["champion_synergy_baseline_stats"].Should().Be(0);
    }

    [Fact]
    public async Task GetAggregationsAsync_ShouldRequireOpsApiKey()
    {
        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/ops/stats/aggregations");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task SeedAggregationsAsync()
    {
        var now = DateTime.UtcNow;
        await using var db = Postgres.CreateDbContext();

        var account = new RiotAccount
        {
            Puuid = "aggregations-puuid-1",
            GameName = "AggOne",
            TagLine = "EUW1",
            PlatformId = "EUW1",
            ProfileIconId = 1,
            SummonerLevel = 100
        };
        db.RiotAccounts.Add(account);
        await db.SaveChangesAsync();

        db.ChampionAggregateScopes.AddRange(
            BuildScope(account.Id, championId: 22, gameVersion: "16.4.1", now),
            BuildScope(account.Id, championId: 64, gameVersion: "16.4.2", now));

        db.ChampionMatchupStats.AddRange(
            BuildMatchup(championId: 22, opponent: 64, patch: "16.4", now),
            BuildMatchup(championId: 22, opponent: 99, patch: "16.5", now),
            BuildMatchup(championId: 64, opponent: 22, patch: "16.4", now));

        db.MainChampionStats.AddRange(
            BuildMain(account.Puuid, "EUW1", championId: 22, isMain: true, now),
            BuildMain("aggregations-puuid-2", "NA1", championId: 22, isMain: true, now),
            BuildMain(account.Puuid, "EUW1", championId: 64, isMain: false, now));

        // Soloq: two synergy-folded, one pending, one pending without a timeline.
        // Plus one non-soloq match that never counts.
        db.Matches.AddRange(
            BuildMatch("AGG_1", queueId: 420, timelineIngested: true, synergyAggregated: true, now),
            BuildMatch("AGG_2", queueId: 420, timelineIngested: true, synergyAggregated: false, now),
            BuildMatch("AGG_3", queueId: 420, timelineIngested: true, synergyAggregated: true, now),
            BuildMatch("AGG_4", queueId: 420, timelineIngested: false, synergyAggregated: false, now),
            BuildMatch("AGG_5", queueId: 440, timelineIngested: true, synergyAggregated: false, now));

        db.MatchParticipants.AddRange(
            BuildParticipant("AGG_1", account.Puuid, account.Id, eloBracket: string.Empty,
                Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001")),
            BuildParticipant("AGG_2", account.Puuid, account.Id, eloBracket: "GOLD",
                Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002")),
            BuildParticipant("AGG_3", "untracked-puuid", riotAccountId: null, eloBracket: string.Empty,
                Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003")));

        await db.SaveChangesAsync();

        await Mongo.GetCollection<ProcessRunDocument>(MongoFixture.ProcessRunsCollection).InsertManyAsync(
        [
            new ProcessRunDocument
            {
                Id = Guid.NewGuid(),
                ProcessName = "ChampionMatchupLeadAggregation",
                StartedAtUtc = now.AddHours(-2),
                FinishedAtUtc = now.AddHours(-2).AddMinutes(3),
                DurationMs = 180_000,
                Status = ProcessRunStatus.Success,
                SummaryJson = """{"matchupRows":3,"leadRows":1}"""
            },
            new ProcessRunDocument
            {
                Id = Guid.NewGuid(),
                ProcessName = "ChampionMatchupLeadAggregation",
                StartedAtUtc = now.AddHours(-1),
                FinishedAtUtc = now.AddHours(-1).AddMinutes(1),
                DurationMs = 60_000,
                Status = ProcessRunStatus.Failed,
                Error = "boom"
            },
            new ProcessRunDocument
            {
                Id = Guid.NewGuid(),
                ProcessName = "ChampionPatternAggregation",
                StartedAtUtc = now.AddHours(-2),
                FinishedAtUtc = now.AddHours(-2).AddMinutes(5),
                DurationMs = 300_000,
                Status = ProcessRunStatus.Success
            }
        ]);
    }

    private static ChampionAggregateScope BuildScope(Guid riotAccountId, int championId, string gameVersion, DateTime now)
        => new()
        {
            RiotAccountId = riotAccountId,
            ChampionId = championId,
            GameVersion = gameVersion,
            PlatformId = "EUW1",
            QueueId = 420,
            Position = "MIDDLE",
            EloBracket = "GOLD",
            // Mains: the population these fixtures have always described; a
            // non-nullable bool is always written, so the column default never
            // applies and an unset flag would seed a non-main.
            IsMain = true,
            Games = 10,
            Wins = 6,
            Kills = 50,
            Deaths = 30,
            Assists = 40,
            LastGameStartTimeUtc = now.AddDays(-1),
            AggregatedAtUtc = now
        };

    private static MainChampionStat BuildMain(string puuid, string platformId, int championId, bool isMain, DateTime now)
        => new()
        {
            Puuid = puuid,
            PlatformId = platformId,
            ChampionId = championId,
            TotalMatches = 20,
            ChampionMatches = isMain ? 15 : 5,
            PlayRate = isMain ? 0.75 : 0.25,
            IsMain = isMain,
            IsOtp = false,
            PrimaryPosition = "MIDDLE",
            CalculatedAtUtc = now.AddHours(-1)
        };

    private static ChampionMatchupStat BuildMatchup(int championId, int opponent, string patch, DateTime now)
        => new()
        {
            ChampionId = championId,
            TeamPosition = "MIDDLE",
            OpponentChampionId = opponent,
            Patch = patch,
            EloBracket = "GOLD",
            Games = 8,
            Wins = 4,
            AggregatedAtUtc = now
        };

    private static Match BuildMatch(string id, int queueId, bool timelineIngested, bool synergyAggregated, DateTime now)
        => new()
        {
            Id = id,
            PlatformId = "EUW1",
            QueueId = queueId,
            MapId = (int)LolMapId.SummonersRift,
            GameMode = "CLASSIC",
            GameType = "MATCHED_GAME",
            GameStartTimeUtc = now.AddDays(-1),
            GameDurationSeconds = 1800,
            GameVersion = "16.4.1",
            CreatedAtUtc = now.AddDays(-1),
            TimelineIngested = timelineIngested,
            SynergyAggregated = synergyAggregated
        };

    private static MatchParticipant BuildParticipant(
        string matchId,
        string puuid,
        Guid? riotAccountId,
        string eloBracket,
        Guid id)
        => new()
        {
            Id = id,
            MatchId = matchId,
            ParticipantId = 1,
            Puuid = puuid,
            RiotAccountId = riotAccountId,
            EloBracket = eloBracket,
            SummonerName = puuid,
            SummonerLevel = 100,
            ChampionId = 22,
            TeamId = 100,
            TeamPosition = "MIDDLE",
            IndividualPosition = "MIDDLE",
            Lane = "MIDDLE",
            Role = "SOLO",
            Win = true,
            Kills = 1,
            Deaths = 1,
            Assists = 1,
            GoldEarned = 10000,
            TotalMinionsKilled = 100,
            NeutralMinionsKilled = 0,
            ChampLevel = 14,
            Item0 = 6672,
            Item1 = 3006,
            Item6 = 3363,
            TrinketItemId = 3363,
            PerksDefense = 5002,
            PerksFlex = 5008,
            PerksOffense = 5005,
            PrimaryStyleId = 8000,
            SubStyleId = 8200,
            Summoner1Id = 4,
            Summoner2Id = 7,
            ItemEvents = [],
            SkillEvents = []
        };
}
