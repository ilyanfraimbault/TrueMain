using Data;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Processes.Components.ProfileAggregation;

/// <summary>
/// The grain of one <c>champion_profile_stats</c> row.
/// </summary>
public readonly record struct ProfileKey(int ChampionId, string Position, string Patch);

/// <summary>
/// The additive sums of one profile row as the fold accumulates them.
/// </summary>
public sealed class ProfileAccumulator
{
    public int Games;
    public int Wins;
    public long GameDurationSecondsSum;
    public long PhysicalDamageSum;
    public long MagicDamageSum;
    public long TrueDamageSum;
    public long TotalHealSum;
    public long HealsOnTeammatesSum;
    public long DamageShieldedSum;
    public long TimeCCingOthersSum;
    public long TotalTimeCCDealtSum;
    public long DamageTakenSum;
    public long DamageSelfMitigatedSum;
    public int TeamDamageTakenGames;
    public long TeamDamageTakenSum;
    public int LaneGamesAt10;
    public long GoldLeadAt10Sum;
    public long XpLeadAt10Sum;
    public int KillsBy10Sum;
    public int LaneGamesAt15;
    public long GoldLeadAt15Sum;
    public long XpLeadAt15Sum;
    public int ItemGames;
    public int CritGames;
    public int ArmorPenetrationGames;
    public int OnHitGames;
    public int AbilityPowerGames;
    public int TankGames;
    public bool? IsRanged;
}

/// <summary>
/// The additive <c>ON CONFLICT ... + EXCLUDED</c> upsert behind
/// <c>ChampionProfileAggregationProcess</c> (#1449); the ranged flag is the one
/// non-additive column and is <c>COALESCE</c>d instead of summed.
/// </summary>
public static class ChampionProfileUpsert
{
    private static readonly AdditiveUpsert<KeyValuePair<ProfileKey, ProfileAccumulator>> Upsert =
        new AdditiveUpsert<KeyValuePair<ProfileKey, ProfileAccumulator>>("champion_profile_stats")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("Position", "text", r => r.Key.Position)
            .Key("Patch", "text", r => r.Key.Patch)
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins)
            .Sum("GameDurationSecondsSum", "bigint", r => r.Value.GameDurationSecondsSum)
            .Sum("PhysicalDamageToChampionsSum", "bigint", r => r.Value.PhysicalDamageSum)
            .Sum("MagicDamageToChampionsSum", "bigint", r => r.Value.MagicDamageSum)
            .Sum("TrueDamageToChampionsSum", "bigint", r => r.Value.TrueDamageSum)
            .Sum("TotalHealSum", "bigint", r => r.Value.TotalHealSum)
            .Sum("HealsOnTeammatesSum", "bigint", r => r.Value.HealsOnTeammatesSum)
            .Sum("DamageShieldedOnTeammatesSum", "bigint", r => r.Value.DamageShieldedSum)
            .Sum("TimeCCingOthersSum", "bigint", r => r.Value.TimeCCingOthersSum)
            .Sum("TotalTimeCCDealtSum", "bigint", r => r.Value.TotalTimeCCDealtSum)
            .Sum("DamageTakenSum", "bigint", r => r.Value.DamageTakenSum)
            .Sum("DamageSelfMitigatedSum", "bigint", r => r.Value.DamageSelfMitigatedSum)
            .Sum("TeamDamageTakenGames", "integer", r => r.Value.TeamDamageTakenGames)
            .Sum("TeamDamageTakenSum", "bigint", r => r.Value.TeamDamageTakenSum)
            .Sum("LaneGamesAt10", "integer", r => r.Value.LaneGamesAt10)
            .Sum("GoldLeadAt10Sum", "bigint", r => r.Value.GoldLeadAt10Sum)
            .Sum("XpLeadAt10Sum", "bigint", r => r.Value.XpLeadAt10Sum)
            .Sum("KillsBy10Sum", "integer", r => r.Value.KillsBy10Sum)
            .Sum("LaneGamesAt15", "integer", r => r.Value.LaneGamesAt15)
            .Sum("GoldLeadAt15Sum", "bigint", r => r.Value.GoldLeadAt15Sum)
            .Sum("XpLeadAt15Sum", "bigint", r => r.Value.XpLeadAt15Sum)
            .Sum("ItemGames", "integer", r => r.Value.ItemGames)
            .Sum("CritGames", "integer", r => r.Value.CritGames)
            .Sum("ArmorPenetrationGames", "integer", r => r.Value.ArmorPenetrationGames)
            .Sum("OnHitGames", "integer", r => r.Value.OnHitGames)
            .Sum("AbilityPowerGames", "integer", r => r.Value.AbilityPowerGames)
            .Sum("TankGames", "integer", r => r.Value.TankGames)
            .Coalesce("IsRanged", "boolean", r => r.Value.IsRanged);

    public static Task WriteAsync(
        TrueMainDbContext db,
        IReadOnlyDictionary<ProfileKey, ProfileAccumulator> profiles,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
        => Upsert.ExecuteAsync(db, profiles, aggregatedAtUtc, ct);

    /// <summary>The statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string Sql => Upsert.Sql;
}
