using Data.BuildFacts;
using Data.ItemContext;

namespace TrueMain.Services.Champions.NextItem;

/// <summary>
/// Whether a held item settles the boots slot. The cohort's boots branch lists the boots the
/// mains complete — never their upgrades, which the game grants later and which replace the
/// boots in the inventory — and a player holds one pair at most, so any finished boots end the
/// slot: the cohort's own, other ones, or an upgrade of either. The plain Boots do not.
/// </summary>
public static class HeldBoots
{
    /// <summary>
    /// The test for one patch: the cohort's boots, plus every finished boots item of
    /// <paramref name="items"/> when the item data could be read.
    /// </summary>
    public static Func<int, bool> Predicate(NextItemModel model, IReadOnlyDictionary<int, ItemMetadata>? items)
    {
        ArgumentNullException.ThrowIfNull(model);

        return itemId => model.IsBoots(itemId)
            || (items is not null
                && items.TryGetValue(itemId, out var item)
                && item.IsBootsItem
                && !item.IsBaseBoots);
    }
}
