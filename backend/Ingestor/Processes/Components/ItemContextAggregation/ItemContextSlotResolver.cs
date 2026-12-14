using Data.BuildFacts;
using Data.Entities;
using Data.ItemContext;

namespace Ingestor.Processes.Components.ItemContextAggregation;

/// <summary>
/// One step of one build, as the fold counts it: the item a game continued into, the item it continued
/// from, and the situations that step may be explained by.
/// </summary>
/// <param name="ParentItemId">The completed item this decision followed, 0 on the branch every game starts on.</param>
/// <param name="ItemId">The item the game went on to complete.</param>
/// <param name="EligibleAxes">The axes this item could mechanically answer (<see cref="ItemContextWhitelist"/>).</param>
/// <param name="DecisionAtMs">
/// When the decision opened, in game milliseconds: the completion of the parent item, 0 on the root
/// branch, null when the timeline does not say. The instant the in-game axes are measured at.
/// </param>
public readonly record struct ItemContextEdge(
    int ParentItemId,
    int ItemId,
    IReadOnlySet<ItemContextAxis> EligibleAxes,
    int? DecisionAtMs = 0);

/// <summary>
/// Reads one participant's build decisions and turns each into the steps the fold counts, each paired
/// with the situations it may be explained by.
/// </summary>
/// <remarks>
/// <para>
/// The decisions come from the same three resolvers every other build surface uses
/// (<see cref="FinalBuildResolver"/>, <see cref="BootsResolver"/>, <see cref="StarterItemAnalyzer"/>), so
/// the sentence can never describe a build the panel above it does not show.
/// </para>
/// <para>
/// <b>The build slot is a chain, the other two are one step.</b> A completed legendary is only chosen
/// after the previous one, so the build items come out as the consecutive edges of the progression, the
/// edges the tree on the page draws. Boots and starters are decided before any item exists, so they hang
/// off the root branch, where they are each other's alternatives.
/// </para>
/// </remarks>
public static class ItemContextSlotResolver
{
    private static readonly IReadOnlySet<ItemContextAxis> NoAxes = new HashSet<ItemContextAxis>();

    public static IReadOnlyDictionary<ItemContextSlot, IReadOnlyList<ItemContextEdge>> Resolve(
        IReadOnlyList<ItemEvent> itemEvents,
        IReadOnlyList<int> finalItems,
        IReadOnlyDictionary<int, ItemMetadata> metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        var starters = StarterItemAnalyzer.Analyze(itemEvents, finalItems, metadata);
        var timedBuild = FinalBuildResolver.ResolveTimed(itemEvents, finalItems, starters.Items, metadata);
        var buildItems = timedBuild.Select(step => step.ItemId).ToList();
        var bootsItemId = BootsResolver.Resolve(itemEvents, finalItems, starters.Items, metadata);

        var resolved = new Dictionary<ItemContextSlot, IReadOnlyList<ItemContextEdge>>();

        // A slot the game says nothing about is left out, never returned empty: the caller counts one
        // denominator game per branch, and an empty starter basket means "no early purchase recorded", not
        // "started with nothing".
        Add(resolved, ItemContextSlot.Build, Chain(timedBuild, metadata));
        Add(resolved, ItemContextSlot.Starter, Root(starters.Items, ItemContextSlot.Starter, metadata));
        Add(resolved, ItemContextSlot.Boots, Root(bootsItemId > 0 ? [bootsItemId] : [], ItemContextSlot.Boots, metadata));

        // When the boots came, as a step of the same build order. No axis: the question is "before or after
        // which legendary", asked whatever the draft.
        var bootsStep = BootsStepResolver.Resolve(itemEvents, buildItems, bootsItemId);
        Add(resolved, ItemContextSlot.BootsTiming, bootsStep > 0 ? [new ItemContextEdge(0, bootsStep, NoAxes)] : []);

        return resolved;
    }

    /// <summary>
    /// The items a resolved build completed (its legendaries and its boots), whose component order the fold
    /// also counts. Starters are bought whole and have none.
    /// </summary>
    public static IReadOnlyList<int> CompletedItems(IReadOnlyDictionary<ItemContextSlot, IReadOnlyList<ItemContextEdge>> resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);

        return
        [
            .. resolved.GetValueOrDefault(ItemContextSlot.Build, []).Select(edge => edge.ItemId),
            .. resolved.GetValueOrDefault(ItemContextSlot.Boots, []).Select(edge => edge.ItemId),
        ];
    }

    private static void Add(
        Dictionary<ItemContextSlot, IReadOnlyList<ItemContextEdge>> resolved,
        ItemContextSlot slot,
        IReadOnlyList<ItemContextEdge> edges)
    {
        if (edges.Count > 0)
        {
            resolved[slot] = edges;
        }
    }

    /// <summary>
    /// The build progression as consecutive edges. An item the patch's metadata does not
    /// know <b>breaks the chain rather than being skipped over</b>: pretending the item
    /// after it followed the item before it would invent a step the game never took, and
    /// the branch it would land on is one a reader could not see on the tree either.
    /// </summary>
    /// <remarks>
    /// <b>A decision opens when its parent is completed</b>: the instant the in-game axes read the enemies'
    /// inventories at. Not the first component bought towards the child: which component comes first is
    /// part of the choice being explained, so measuring there would leak the decision into its own context.
    /// The parent's completion is the last instant at which every sibling was still equally open.
    /// </remarks>
    private static List<ItemContextEdge> Chain(
        IReadOnlyList<(int ItemId, int? CompletedAtMs)> steps,
        IReadOnlyDictionary<int, ItemMetadata> metadata)
    {
        var edges = new List<ItemContextEdge>();
        var parentItemId = 0;
        int? decisionAtMs = 0;

        foreach (var (itemId, completedAtMs) in steps)
        {
            if (itemId <= 0 || !metadata.TryGetValue(itemId, out var item))
            {
                break;
            }

            edges.Add(new ItemContextEdge(parentItemId, itemId, ItemContextWhitelist.For(item, ItemContextSlot.Build), decisionAtMs));
            parentItemId = itemId;
            decisionAtMs = completedAtMs;
        }

        return edges;
    }

    /// <summary>
    /// A slot whose items are all decided at once, before any completed item exists: they
    /// hang off the root branch and are each other's alternatives. An item the patch's
    /// metadata does not know is dropped rather than counted blind — without its categories
    /// there is no way to say which situations it could answer.
    /// </summary>
    private static List<ItemContextEdge> Root(
        IReadOnlyList<int> itemIds,
        ItemContextSlot slot,
        IReadOnlyDictionary<int, ItemMetadata> metadata)
    {
        var edges = new List<ItemContextEdge>();
        foreach (var itemId in itemIds)
        {
            if (itemId > 0 && metadata.TryGetValue(itemId, out var item))
            {
                edges.Add(new ItemContextEdge(0, itemId, ItemContextWhitelist.For(item, slot)));
            }
        }

        return edges;
    }
}
