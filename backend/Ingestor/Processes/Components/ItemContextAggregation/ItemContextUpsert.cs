using Data;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Processes.Components.ItemContextAggregation;

/// <summary>
/// The two additive <c>ON CONFLICT ... + EXCLUDED</c> upserts behind the item-context fold
/// (#1450): the per-step numerators and the per-branch denominators, written in the caller's
/// transaction so a batch can never leave one without the other.
/// </summary>
public static class ItemContextUpsert
{
    private static readonly AdditiveUpsert<KeyValuePair<ItemContextStatKey, ItemContextCounter>> StatsUpsert =
        new AdditiveUpsert<KeyValuePair<ItemContextStatKey, ItemContextCounter>>("champion_item_context_stats")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("Position", "text", r => r.Key.Position)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key("Slot", "text", r => r.Key.Slot.ToString())
            .Key("ParentItemId", "integer", r => r.Key.ParentItemId)
            .Key("ItemId", "integer", r => r.Key.ItemId)
            .Key("Axis", "text", r => r.Key.Axis.ToString())
            .Key("Bucket", "text", r => r.Key.Bucket.ToString())
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins);

    private static readonly AdditiveUpsert<KeyValuePair<ItemContextTotalKey, ItemContextCounter>> TotalsUpsert =
        new AdditiveUpsert<KeyValuePair<ItemContextTotalKey, ItemContextCounter>>("champion_item_context_totals")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("Position", "text", r => r.Key.Position)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key("Slot", "text", r => r.Key.Slot.ToString())
            .Key("ParentItemId", "integer", r => r.Key.ParentItemId)
            .Key("Axis", "text", r => r.Key.Axis.ToString())
            .Key("Bucket", "text", r => r.Key.Bucket.ToString())
            .Sum("Games", "integer", r => r.Value.Games)
            .Sum("Wins", "integer", r => r.Value.Wins);

    /// <summary>The numerators' statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string StatsSql => StatsUpsert.Sql;

    /// <summary>The denominators' statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string TotalsSql => TotalsUpsert.Sql;

    public static async Task WriteAsync(
        TrueMainDbContext db,
        ItemContextAccumulator accumulator,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(accumulator);

        await StatsUpsert.ExecuteAsync(db, accumulator.Stats, aggregatedAtUtc, ct);
        await TotalsUpsert.ExecuteAsync(db, accumulator.Totals, aggregatedAtUtc, ct);
    }
}
