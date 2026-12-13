using System.Collections.Frozen;
using Data.BuildFacts;
using Data.Statics;

namespace TrueMain.TestKit;

/// <summary>
/// An <see cref="IItemMetadataProvider"/> that serves the same item table for every patch, so a
/// build or aggregation test classifies items from the handful it seeded instead of from
/// CommunityDragon.
/// </summary>
public sealed class StaticItemMetadataProvider(IReadOnlyDictionary<int, ItemMetadata> items) : IItemMetadataProvider
{
    public Task<StaticData<IReadOnlyDictionary<int, ItemMetadata>>> GetItemsAsync(string gameVersion, CancellationToken ct)
        => Task.FromResult(StaticData<IReadOnlyDictionary<int, ItemMetadata>>.Available(items));

    /// <summary>A purchasable 3000-gold final item carrying <paramref name="categories"/>.</summary>
    public static ItemMetadata FinalItem(int id, params string[] categories)
        => new(id, 3000, true, false, false, false, true, false)
        {
            Categories = categories.ToFrozenSet(StringComparer.Ordinal),
        };
}
