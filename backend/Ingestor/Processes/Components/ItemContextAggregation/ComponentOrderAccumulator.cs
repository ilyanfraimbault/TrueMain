using Data;
using Data.BuildFacts;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Processes.Components.ItemContextAggregation;

/// <summary>The grain of a <c>champion_item_component_orders</c> row.</summary>
public readonly record struct ComponentOrderKey(
    int ChampionId,
    string Position,
    string Patch,
    int ItemId,
    int ComponentId,
    int Occurrence,
    int Rank);

/// <summary>
/// Accumulates one batch of games into the component-order counters (#2183) and writes them
/// with the same additive <c>ON CONFLICT ... + EXCLUDED</c> upsert as the item-context counters,
/// in the batch's transaction, so a match is never flagged with only half of its fold written.
/// </summary>
public sealed class ComponentOrderAccumulator
{
    private static readonly AdditiveUpsert<KeyValuePair<ComponentOrderKey, int>> Upsert =
        new AdditiveUpsert<KeyValuePair<ComponentOrderKey, int>>("champion_item_component_orders")
            .Key("ChampionId", "integer", r => r.Key.ChampionId)
            .Key("Position", "text", r => r.Key.Position)
            .Key("Patch", "text", r => r.Key.Patch)
            .Key("ItemId", "integer", r => r.Key.ItemId)
            .Key("ComponentId", "integer", r => r.Key.ComponentId)
            .Key("Occurrence", "integer", r => r.Key.Occurrence)
            .Key("Rank", "integer", r => r.Key.Rank)
            .Sum("Games", "integer", r => r.Value);

    private readonly Dictionary<ComponentOrderKey, int> _games = [];

    public IReadOnlyDictionary<ComponentOrderKey, int> Games => _games;

    /// <summary>Folds one participant's component orders (<see cref="ComponentOrderResolver"/>).</summary>
    public void Add(ItemContextScope scope, IReadOnlyList<ComponentOrder> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);

        foreach (var order in orders)
        {
            foreach (var rank in order.Ranks)
            {
                var key = new ComponentOrderKey(
                    scope.ChampionId, scope.Position, scope.Patch, order.ItemId, rank.ComponentId, rank.Occurrence, rank.Rank);
                _games[key] = _games.GetValueOrDefault(key) + 1;
            }
        }
    }

    /// <summary>The statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string Sql => Upsert.Sql;

    public Task WriteAsync(TrueMainDbContext db, DateTime aggregatedAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return Upsert.ExecuteAsync(db, _games, aggregatedAtUtc, ct);
    }
}
