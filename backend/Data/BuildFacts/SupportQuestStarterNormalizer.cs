using Data.Entities;

namespace Data.BuildFacts;

/// <summary>
/// The support-quest family pass of <see cref="StarterItemAnalyzer.Analyze"/>: which member of the
/// World Atlas chain the starter slot shows.
/// </summary>
internal static class SupportQuestStarterNormalizer
{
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
    internal static void Normalize(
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
        if (itemId is not > 0 || StarterItemAnalyzer.ShouldIgnoreStarterItem(itemId.Value))
        {
            return;
        }

        starterItems.Add(itemId.Value);
    }
}
