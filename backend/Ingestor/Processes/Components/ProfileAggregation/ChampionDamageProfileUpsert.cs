using Data;
using Data.BuildFacts;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Processes.Components.ProfileAggregation;

/// <summary>
/// The grain of one <c>champion_damage_profile_stats</c> row (#1905).
/// </summary>
public readonly record struct DamageProfileKey(int ChampionId, string Position, string Patch, ItemArchetype Archetype);

/// <summary>The additive sums of one damage-profile row as the fold accumulates them.</summary>
public sealed class DamageProfileAccumulator
{
    public int Games;
    public long PhysicalDamageSum;
    public long MagicDamageSum;
    public long TrueDamageSum;
}

/// <summary>
/// The additive <c>ON CONFLICT ... + EXCLUDED</c> upsert of the per-archetype damage
/// sums, written in the same transaction as <see cref="ChampionProfileUpsert"/> so the
/// two tables are folded from exactly the same matches.
/// </summary>
public static class ChampionDamageProfileUpsert
{
    private static readonly AdditiveUpsert<KeyValuePair<DamageProfileKey, DamageProfileAccumulator>> Upsert =
        new AdditiveUpsert<KeyValuePair<DamageProfileKey, DamageProfileAccumulator>>("champion_damage_profile_stats")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("Position", "text", r => r.Key.Position)
            .Key("Patch", "text", r => r.Key.Patch)
            // By name: the column is the enum's string conversion (see its configuration).
            .Key("Archetype", "text", r => r.Key.Archetype.ToString())
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("PhysicalDamageToChampionsSum", "bigint", r => r.Value.PhysicalDamageSum)
            .Sum("MagicDamageToChampionsSum", "bigint", r => r.Value.MagicDamageSum)
            .Sum("TrueDamageToChampionsSum", "bigint", r => r.Value.TrueDamageSum);

    public static Task WriteAsync(
        TrueMainDbContext db,
        IReadOnlyDictionary<DamageProfileKey, DamageProfileAccumulator> profiles,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
        => Upsert.ExecuteAsync(db, profiles, aggregatedAtUtc, ct);

    /// <summary>The statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string Sql => Upsert.Sql;
}
