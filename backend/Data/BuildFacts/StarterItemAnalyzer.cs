using Core.Lol.Items;
using Data.Entities;

namespace Data.BuildFacts;

public static class StarterItemAnalyzer
{
    private const int StarterPurchaseWindowMs = 120_000;
    private const int StarterBatchGapMs = 15_000;
    private const int StarterMaxTotalCost = 500;

    public static List<int> BuildStarterItems(
        IReadOnlyList<ItemEvent> itemEvents,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
        => Analyze(itemEvents, [], itemMetadataById).Items;

    public static List<int> BuildStarterItems(
        IReadOnlyList<ItemEvent> itemEvents,
        IReadOnlyList<int> finalItems,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
        => Analyze(itemEvents, finalItems, itemMetadataById).Items;

    /// <summary>
    /// Same fold as <see cref="BuildStarterItems(IReadOnlyList{ItemEvent}, IReadOnlyDictionary{int, ItemMetadata})"/>
    /// with no final inventory to disambiguate a support quest.
    /// </summary>
    public static StarterItemsAnalysis Analyze(
        IReadOnlyList<ItemEvent> itemEvents,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
        => Analyze(itemEvents, [], itemMetadataById);

    /// <summary>
    /// Resolves the starter basket and the reasoning around it: the reason code for an empty or
    /// rejected basket, and the paid total the 500g budget is checked against. Callers feed
    /// <see cref="StarterItemsAnalysis.Items"/> into <see cref="FinalBuildResolver"/> and
    /// <see cref="BootsResolver"/>, which must be told which items were starters or they count them as
    /// build slots. <see cref="BuildStarterItems(IReadOnlyList{ItemEvent}, IReadOnlyList{int}, IReadOnlyDictionary{int, ItemMetadata})"/>
    /// is the shorthand for callers that only want the basket.
    /// </summary>
    public static StarterItemsAnalysis Analyze(
        IReadOnlyList<ItemEvent> itemEvents,
        IReadOnlyList<int> finalItems,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        var orderedEvents = itemEvents
            .OrderBy(itemEvent => itemEvent.TimestampMs)
            .ToArray();

        var earlyEvents = ExtractStarterBatchEvents(orderedEvents);

        if (earlyEvents.Length == 0)
        {
            return new StarterItemsAnalysis([], "NoEarlyEvents", 0, earlyEvents);
        }

        var starterItems = new List<int>();
        var ignoredOverflowPurchases = new List<int>();

        foreach (var itemEvent in earlyEvents)
        {
            switch (ItemEventTypes.Classify(itemEvent.EventType))
            {
                case ItemEventKind.Purchased:
                    TryAddStarterItem(starterItems, itemEvent.ItemId, itemMetadataById, ignoredOverflowPurchases);
                    break;
                case ItemEventKind.Sold:
                    RemoveStarterItem(starterItems, itemEvent.ItemId);
                    break;
                case ItemEventKind.Undo:
                    RemoveStarterItem(starterItems, itemEvent.BeforeId ?? itemEvent.ItemId);
                    TryAddStarterItem(starterItems, itemEvent.AfterId, itemMetadataById, ignoredOverflowPurchases);
                    break;
            }
        }

        NormalizeSupportQuestStarterItem(starterItems, orderedEvents, finalItems, itemMetadataById);

        if (starterItems.Count == 0)
        {
            return new StarterItemsAnalysis([], "EmptyBasketAfterEarlyEvents", 0, earlyEvents);
        }

        SortStarterItemsCanonically(starterItems, itemMetadataById);

        var totalCost = 0;
        foreach (var itemId in starterItems)
        {
            if (!ShouldCountTowardStarterBudget(itemId, itemMetadataById))
            {
                continue;
            }

            if (!itemMetadataById.TryGetValue(itemId, out var metadata) || metadata.PriceTotal <= 0)
            {
                return new StarterItemsAnalysis([], $"MissingOrInvalidMetadata:{itemId}", 0, earlyEvents);
            }

            totalCost += metadata.PriceTotal;
        }

        var reason = ignoredOverflowPurchases.Count > 0
            ? $"DetectedIgnoringOverflow:{string.Join(",", ignoredOverflowPurchases)}"
            : "Detected";
        return new StarterItemsAnalysis(starterItems, reason, totalCost, earlyEvents);
    }

    // Display order: most-expensive first, ties by item id ascending (Doran's first, then potions).
    // It is only display order: it depends on patch prices and on metadata being present, so the
    // dimension row's identity lives in the generated CanonicalKey column instead. Do not make
    // anything depend on it.
    private static void SortStarterItemsCanonically(
        List<int> starterItems,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        starterItems.Sort((left, right) =>
        {
            var leftPrice = itemMetadataById.TryGetValue(left, out var leftMeta) ? leftMeta.PriceTotal : 0;
            var rightPrice = itemMetadataById.TryGetValue(right, out var rightMeta) ? rightMeta.PriceTotal : 0;
            var byPrice = rightPrice.CompareTo(leftPrice);
            return byPrice != 0 ? byPrice : left.CompareTo(right);
        });
    }

    private static void TryAddStarterItem(
        ICollection<int> starterItems,
        int? itemId,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById,
        ICollection<int> ignoredOverflowPurchases)
    {
        if (itemId is not > 0 || ShouldIgnoreStarterItem(itemId.Value))
        {
            return;
        }

        if (!itemMetadataById.TryGetValue(itemId.Value, out var metadata) || metadata.PriceTotal <= 0)
        {
            starterItems.Add(itemId.Value);
            return;
        }

        var currentTotal = 0;
        foreach (var existingItemId in starterItems)
        {
            if (!ShouldCountTowardStarterBudget(existingItemId, itemMetadataById))
            {
                continue;
            }

            if (!itemMetadataById.TryGetValue(existingItemId, out var existingMetadata) || existingMetadata.PriceTotal <= 0)
            {
                starterItems.Add(itemId.Value);
                return;
            }

            currentTotal += existingMetadata.PriceTotal;
        }

        if (currentTotal + metadata.PriceTotal > StarterMaxTotalCost)
        {
            ignoredOverflowPurchases.Add(itemId.Value);
            return;
        }

        starterItems.Add(itemId.Value);
    }

    private static void RemoveStarterItem(List<int> starterItems, int? itemId)
    {
        if (itemId is not > 0)
        {
            return;
        }

        for (var index = starterItems.Count - 1; index >= 0; index--)
        {
            if (starterItems[index] != itemId.Value)
            {
                continue;
            }

            starterItems.RemoveAt(index);
            return;
        }
    }

    /// <summary>
    /// Normalize the support-quest family in the starter list. World Atlas is gifted at game start
    /// (no <c>ITEM_PURCHASED</c> event), so the early-events loop typically captures only
    /// <c>[2003, 2003]</c> for a support; the completion (Bloodsong, etc.) is what the starter slot
    /// should show once the quest finishes.
    ///
    /// Riot's timeline is inconsistent, so detection reads two signals:
    /// - <paramref name="orderedEvents"/>: <c>ITEM_PURCHASED</c> for the completion is often missing,
    ///   but the intermediates' <c>ITEM_DESTROYED</c> on transformation is reliable.
    /// - <paramref name="finalItems"/>: the end-of-game inventory almost always holds the completion
    ///   when the quest finished. This is the authoritative signal.
    ///
    /// Intermediates count toward the "lane intent" fallback but never replace the root.
    ///
    /// Rules:
    /// - Completion observed in events or final inventory → strip any root/intermediate the early loop
    ///   captured and surface the completion. Riot's chain is single-branch per match, so the first
    ///   completion seen is safe.
    /// - No completion, but a family member already in the starter list → leave it alone.
    /// - No completion, no family in starter, but family members referenced anywhere → surface the
    ///   patch's root so lane intent isn't lost.
    /// - Non-support match: nothing to do.
    /// </summary>
    private static void NormalizeSupportQuestStarterItem(
        List<int> starterItems,
        IReadOnlyList<ItemEvent> orderedEvents,
        IReadOnlyList<int> finalItems,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        int? observedCompletion = null;
        var referencesFamily = false;

        foreach (var itemEvent in orderedEvents)
        {
            foreach (var (candidate, provesOwnership) in EnumerateRelevantItemIds(itemEvent))
            {
                if (!itemMetadataById.TryGetValue(candidate, out var metadata))
                {
                    continue;
                }

                if (metadata.IsSupportQuestCompletion)
                {
                    // Only a held completion counts. A destroyed one is somebody else's, and
                    // an undo's before-side was never held — see EnumerateRelevantItemIds.
                    if (!provesOwnership)
                    {
                        continue;
                    }

                    observedCompletion ??= candidate;
                    referencesFamily = true;
                }
                else if (metadata.IsSupportQuestStarter || metadata.IsSupportQuestIntermediate)
                {
                    // A destroyed root or intermediate is the gifted World Atlas
                    // transforming, which is the whole reason this fallback exists.
                    referencesFamily = true;
                }
            }
        }

        foreach (var itemId in finalItems)
        {
            if (itemId <= 0 || !itemMetadataById.TryGetValue(itemId, out var metadata))
            {
                continue;
            }
            if (metadata.IsSupportQuestCompletion)
            {
                observedCompletion ??= itemId;
                referencesFamily = true;
            }
            else if (metadata.IsSupportQuestStarter || metadata.IsSupportQuestIntermediate)
            {
                referencesFamily = true;
            }
        }

        if (observedCompletion is > 0)
        {
            // Quest finished: strip any root/intermediate the early loop kept,
            // then add the completion if it isn't already there.
            for (var i = starterItems.Count - 1; i >= 0; i--)
            {
                if (!itemMetadataById.TryGetValue(starterItems[i], out var metadata))
                {
                    continue;
                }
                if (metadata.IsSupportQuestStarter || metadata.IsSupportQuestIntermediate)
                {
                    starterItems.RemoveAt(i);
                }
            }
            if (!starterItems.Contains(observedCompletion.Value))
            {
                TryAddStarterItemIgnoringBudget(starterItems, observedCompletion.Value);
            }
            return;
        }

        if (starterItems.Any(itemId => IsSupportQuestFamilyMember(itemId, itemMetadataById)))
        {
            return;
        }

        if (!referencesFamily)
        {
            return;
        }

        var rootId = ResolveSupportQuestRoot(itemMetadataById);
        if (rootId > 0)
        {
            TryAddStarterItemIgnoringBudget(starterItems, rootId);
        }
    }

    /// <summary>
    /// Item ids referenced by an event, for the quest-family scan, each paired with whether that
    /// specific candidate proves the participant held it.
    ///
    /// <para>
    /// This matters for the completions (Celestial Opposition, Dream Maker, Solstice Sleigh, Bloodsong),
    /// which are injected into the basket past its 500 g budget: junglers' event streams carry
    /// <c>ITEM_DESTROYED</c> events naming a completion they never held, which must not read as a
    /// finished quest.
    /// </para>
    ///
    /// <para>
    /// <c>ITEM_PURCHASED</c> proves ownership of <see cref="ItemEvent.ItemId"/>. <c>ITEM_UNDO</c> proves
    /// ownership of <see cref="ItemEvent.AfterId"/> only, what the player is left holding, never of
    /// <see cref="ItemEvent.BeforeId"/>, what they give back. A destroyed root or intermediate stays
    /// trusted for the family-reference fallback: that is what a support's own World Atlas looks like
    /// when it transforms, the only trace of an item gifted without <c>ITEM_PURCHASED</c>.
    /// </para>
    /// </summary>
    private static IEnumerable<(int ItemId, bool ProvesOwnership)> EnumerateRelevantItemIds(ItemEvent itemEvent)
    {
        var kind = ItemEventTypes.Classify(itemEvent.EventType);
        var isPurchase = kind == ItemEventKind.Purchased;
        var isUndo = kind == ItemEventKind.Undo;

        if (itemEvent.ItemId > 0)
        {
            yield return (itemEvent.ItemId, isPurchase);
        }
        if (itemEvent.BeforeId is > 0)
        {
            yield return (itemEvent.BeforeId.Value, false);
        }
        if (itemEvent.AfterId is > 0)
        {
            yield return (itemEvent.AfterId.Value, isUndo);
        }
    }

    private static int ResolveSupportQuestRoot(IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        foreach (var (id, metadata) in itemMetadataById)
        {
            if (metadata.IsSupportQuestStarter)
            {
                return id;
            }
        }
        return 0;
    }

    private static bool IsSupportQuestFamilyMember(
        int itemId,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        if (!itemMetadataById.TryGetValue(itemId, out var metadata))
        {
            return false;
        }
        return metadata.IsSupportQuestStarter
            || metadata.IsSupportQuestIntermediate
            || metadata.IsSupportQuestCompletion;
    }

    private static void TryAddStarterItemIgnoringBudget(
        ICollection<int> starterItems,
        int? itemId)
    {
        if (itemId is not > 0 || ShouldIgnoreStarterItem(itemId.Value))
        {
            return;
        }

        starterItems.Add(itemId.Value);
    }

    private static ItemEvent[] ExtractStarterBatchEvents(IReadOnlyList<ItemEvent> orderedEvents)
    {
        var batch = new List<ItemEvent>();
        int? previousTimestampMs = null;

        foreach (var itemEvent in orderedEvents)
        {
            if (itemEvent.TimestampMs > StarterPurchaseWindowMs)
            {
                break;
            }

            if (batch.Count == 0)
            {
                batch.Add(itemEvent);
                previousTimestampMs = itemEvent.TimestampMs;
                continue;
            }

            if (previousTimestampMs.HasValue && itemEvent.TimestampMs - previousTimestampMs.Value > StarterBatchGapMs)
            {
                break;
            }

            batch.Add(itemEvent);
            previousTimestampMs = itemEvent.TimestampMs;
        }

        return batch.ToArray();
    }

    internal static bool ShouldIgnoreStarterItem(int itemId)
        => LolItemIds.Trinkets.All.Contains(itemId);

    /// <summary>
    /// Items that do not count toward the 500g starter budget. Trinkets are free; support-quest family
    /// members are held from minute 0, and a completion's late price must not push legitimate starter
    /// items out of the budget.
    /// </summary>
    internal static bool ShouldCountTowardStarterBudget(
        int itemId,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadataById)
    {
        if (ShouldIgnoreStarterItem(itemId))
        {
            return false;
        }
        if (!itemMetadataById.TryGetValue(itemId, out var metadata))
        {
            return true;
        }
        return !metadata.IsSupportQuestStarter
            && !metadata.IsSupportQuestIntermediate
            && !metadata.IsSupportQuestCompletion;
    }
}

/// <summary>
/// The outcome of <see cref="StarterItemAnalyzer.Analyze(IReadOnlyList{ItemEvent}, IReadOnlyList{int}, IReadOnlyDictionary{int, ItemMetadata})"/>.
/// </summary>
/// <param name="Items">
/// The starter basket in canonical order, empty when none could be resolved. Passed on to the build
/// and boots resolvers.
/// </param>
/// <param name="Reason">
/// Why the basket looks the way it does: <c>Detected</c>, <c>DetectedIgnoringOverflow:…</c>,
/// <c>NoEarlyEvents</c>, <c>EmptyBasketAfterEarlyEvents</c> or <c>MissingOrInvalidMetadata:…</c>.
/// Nothing branches on it: it tells "no starters" from "broken metadata" when a basket is
/// investigated by hand.
/// </param>
/// <param name="TotalCost">
/// Gold paid for the basket, counting only items that count toward the 500g budget (a gifted
/// support-quest root does not).
/// </param>
/// <param name="EarlyEvents">
/// The purchase batch the basket was derived from, in timestamp order.
/// </param>
public sealed record StarterItemsAnalysis(
    List<int> Items,
    string Reason,
    int TotalCost,
    IReadOnlyList<ItemEvent> EarlyEvents);
