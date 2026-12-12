using AwesomeAssertions;
using Ingestor.Persistence;
using Ingestor.Processes.Components.IncrementalFolds;
using Ingestor.Processes.Components.ItemContextAggregation;
using Ingestor.Processes.Components.ProfileAggregation;

namespace TrueMain.UnitTests;

/// <summary>
/// The statement the incremental folds' additive upserts are generated into (#1239).
/// Pinned verbatim against the hand-written shape each fold used to carry, so a change to
/// the generator shows up as a diff of the SQL every aggregate table receives.
/// </summary>
public sealed class AdditiveUpsertTests
{
    [Fact]
    public void Sql_InsertsFromUnnest_AndAddsEveryCounterOnConflict()
    {
        var upsert = new AdditiveUpsert<(int Champion, string Patch, int Bans, long Gold)>("champion_ban_stats")
            .Key("ChampionId", "integer", r => r.Champion)
            .Key("elo_bracket", "text", r => r.Patch)
            .Sum("Bans", "integer", r => r.Bans)
            .Sum("GoldSum", "bigint", r => r.Gold);

        upsert.Sql.Should().Be(
            """
            INSERT INTO champion_ban_stats
                ("Id", "ChampionId", "elo_bracket", "Bans", "GoldSum", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::integer[], @c3::bigint[])
                AS t(c0, c1, c2, c3)
            ON CONFLICT ("ChampionId", "elo_bracket") DO UPDATE SET
                "Bans" = champion_ban_stats."Bans" + EXCLUDED."Bans",
                "GoldSum" = champion_ban_stats."GoldSum" + EXCLUDED."GoldSum",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void Sql_RefusesATableWithoutAKey()
    {
        var upsert = new AdditiveUpsert<int>("t").Sum("Games", "integer", r => r);

        var act = () => upsert.Sql;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Sql_RefusesATableWithoutACounter()
    {
        var upsert = new AdditiveUpsert<int>("t").Key("ChampionId", "integer", r => r);

        var act = () => upsert.Sql;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Key_RefusesAColumnDeclaredAfterTheStatementWasBuilt()
    {
        var upsert = new AdditiveUpsert<int>("t")
            .Key("ChampionId", "integer", r => r)
            .Sum("Games", "integer", r => r);
        _ = upsert.Sql;

        var act = () => upsert.Sum("Wins", "integer", r => r);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Sql_OrdersByTheKeysInDeclarationOrder_AndCoalescesAnAttribute()
    {
        var upsert = new AdditiveUpsert<(int Champion, string Patch, int Games, bool? Ranged)>("some_stats")
            .Key("ChampionId", "integer", r => r.Champion)
            .Key("Patch", "text", r => r.Patch)
            .Sum("Games", "integer", r => r.Games)
            .Coalesce("IsRanged", "boolean", r => r.Ranged)
            .OrderByKey();

        upsert.Sql.Should().Be(
            """
            INSERT INTO some_stats
                ("Id", "ChampionId", "Patch", "Games", "IsRanged", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::integer[], @c3::boolean[])
                AS t(c0, c1, c2, c3)
            ORDER BY t.c0, t.c1
            ON CONFLICT ("ChampionId", "Patch") DO UPDATE SET
                "Games" = some_stats."Games" + EXCLUDED."Games",
                "IsRanged" = COALESCE(EXCLUDED."IsRanged", some_stats."IsRanged"),
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void OrderByKey_RefusesAStatementAlreadyBuilt()
    {
        var upsert = new AdditiveUpsert<int>("t")
            .Key("ChampionId", "integer", r => r)
            .Sum("Games", "integer", r => r);
        _ = upsert.Sql;

        var act = () => upsert.OrderByKey();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void PaceBenchmark_TakesItsRowsInConflictKeyOrder()
    {
        // The hand-written statement's ORDER BY t.position, t.patch, t.tier, t.minute, t.metric, t.bucket (#2448).
        PaceBenchmarkStatRepository.Sql.Should().Be(
            """
            INSERT INTO pace_benchmark_stats
                ("Id", "Position", "Patch", "Tier", "Minute", "Metric", "Bucket", "Count", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, t.c6, @aggAt
            FROM unnest(@c0::text[], @c1::text[], @c2::text[], @c3::integer[], @c4::text[], @c5::integer[], @c6::bigint[])
                AS t(c0, c1, c2, c3, c4, c5, c6)
            ORDER BY t.c0, t.c1, t.c2, t.c3, t.c4, t.c5
            ON CONFLICT ("Position", "Patch", "Tier", "Minute", "Metric", "Bucket") DO UPDATE SET
                "Count" = pace_benchmark_stats."Count" + EXCLUDED."Count",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void FormBenchmark_TakesItsRowsInConflictKeyOrder()
    {
        // The hand-written statement's ORDER BY t.position, t.patch, t.tier, t.metric, t.bucket (#2448).
        FormBenchmarkStatRepository.Sql.Should().Be(
            """
            INSERT INTO form_benchmark_stats
                ("Id", "Position", "Patch", "Tier", "Metric", "Bucket", "Count", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, @aggAt
            FROM unnest(@c0::text[], @c1::text[], @c2::text[], @c3::text[], @c4::integer[], @c5::bigint[])
                AS t(c0, c1, c2, c3, c4, c5)
            ORDER BY t.c0, t.c1, t.c2, t.c3, t.c4
            ON CONFLICT ("Position", "Patch", "Tier", "Metric", "Bucket") DO UPDATE SET
                "Count" = form_benchmark_stats."Count" + EXCLUDED."Count",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void DamageProfile_AddsItsSums()
    {
        // No ORDER BY: the hand-written statement had none.
        ChampionDamageProfileUpsert.Sql.Should().Be(
            """
            INSERT INTO champion_damage_profile_stats
                ("Id", "ChampionId", "Position", "Patch", "Archetype", "Games", "PhysicalDamageToChampionsSum", "MagicDamageToChampionsSum", "TrueDamageToChampionsSum", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, t.c6, t.c7, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::text[], @c3::text[], @c4::integer[], @c5::bigint[], @c6::bigint[], @c7::bigint[])
                AS t(c0, c1, c2, c3, c4, c5, c6, c7)
            ON CONFLICT ("ChampionId", "Position", "Patch", "Archetype") DO UPDATE SET
                "Games" = champion_damage_profile_stats."Games" + EXCLUDED."Games",
                "PhysicalDamageToChampionsSum" = champion_damage_profile_stats."PhysicalDamageToChampionsSum" + EXCLUDED."PhysicalDamageToChampionsSum",
                "MagicDamageToChampionsSum" = champion_damage_profile_stats."MagicDamageToChampionsSum" + EXCLUDED."MagicDamageToChampionsSum",
                "TrueDamageToChampionsSum" = champion_damage_profile_stats."TrueDamageToChampionsSum" + EXCLUDED."TrueDamageToChampionsSum",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void ItemContextStats_AddsGamesAndWins()
    {
        // No ORDER BY: the hand-written statement had none.
        ItemContextUpsert.StatsSql.Should().Be(
            """
            INSERT INTO champion_item_context_stats
                ("Id", "ChampionId", "Position", "Patch", "Slot", "ParentItemId", "ItemId", "Axis", "Bucket", "Games", "Wins", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, t.c6, t.c7, t.c8, t.c9, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::text[], @c3::text[], @c4::integer[], @c5::integer[], @c6::text[], @c7::text[], @c8::integer[], @c9::integer[])
                AS t(c0, c1, c2, c3, c4, c5, c6, c7, c8, c9)
            ON CONFLICT ("ChampionId", "Position", "Patch", "Slot", "ParentItemId", "ItemId", "Axis", "Bucket") DO UPDATE SET
                "Games" = champion_item_context_stats."Games" + EXCLUDED."Games",
                "Wins" = champion_item_context_stats."Wins" + EXCLUDED."Wins",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void ItemContextTotals_AddsGamesAndWins()
    {
        // No ORDER BY: the hand-written statement had none.
        ItemContextUpsert.TotalsSql.Should().Be(
            """
            INSERT INTO champion_item_context_totals
                ("Id", "ChampionId", "Position", "Patch", "Slot", "ParentItemId", "Axis", "Bucket", "Games", "Wins", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, t.c6, t.c7, t.c8, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::text[], @c3::text[], @c4::integer[], @c5::text[], @c6::text[], @c7::integer[], @c8::integer[])
                AS t(c0, c1, c2, c3, c4, c5, c6, c7, c8)
            ON CONFLICT ("ChampionId", "Position", "Patch", "Slot", "ParentItemId", "Axis", "Bucket") DO UPDATE SET
                "Games" = champion_item_context_totals."Games" + EXCLUDED."Games",
                "Wins" = champion_item_context_totals."Wins" + EXCLUDED."Wins",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void ComponentOrders_AddsGames()
    {
        // No ORDER BY: the hand-written statement had none.
        ComponentOrderAccumulator.Sql.Should().Be(
            """
            INSERT INTO champion_item_component_orders
                ("Id", "ChampionId", "Position", "Patch", "ItemId", "ComponentId", "Occurrence", "Rank", "Games", "AggregatedAtUtc")
            SELECT gen_random_uuid(), t.c0, t.c1, t.c2, t.c3, t.c4, t.c5, t.c6, t.c7, @aggAt
            FROM unnest(@c0::integer[], @c1::text[], @c2::text[], @c3::integer[], @c4::integer[], @c5::integer[], @c6::integer[], @c7::integer[])
                AS t(c0, c1, c2, c3, c4, c5, c6, c7)
            ON CONFLICT ("ChampionId", "Position", "Patch", "ItemId", "ComponentId", "Occurrence", "Rank") DO UPDATE SET
                "Games" = champion_item_component_orders."Games" + EXCLUDED."Games",
                "AggregatedAtUtc" = EXCLUDED."AggregatedAtUtc"
            """.ReplaceLineEndings());
    }

    [Fact]
    public void ChampionProfile_AddsItsSums_AndCoalescesTheRangedFlag()
    {
        var sql = ChampionProfileUpsert.Sql;

        // The hand-written statement: no ORDER BY, 28 additive sums, the ranged flag kept when unknown.
        sql.Should().StartWith("INSERT INTO champion_profile_stats");
        sql.Should().NotContain("ORDER BY");
        sql.Should().Contain("ON CONFLICT (\"ChampionId\", \"Position\", \"Patch\") DO UPDATE SET");
        sql.Split("+ EXCLUDED.").Should().HaveCount(29);
        sql.Should().Contain("\"IsRanged\" = COALESCE(EXCLUDED.\"IsRanged\", champion_profile_stats.\"IsRanged\"),");
        sql.Should().Contain("\"KillsBy10Sum\" = champion_profile_stats.\"KillsBy10Sum\" + EXCLUDED.\"KillsBy10Sum\",");
    }
}
