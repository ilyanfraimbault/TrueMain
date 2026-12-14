using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Builds;

/// <summary>
/// The "core build path": the most representative item progression of a
/// <c>(champion, position, firstItem, primaryKeystone)</c> slice, shared by the detail builds
/// query and the directory so a list row and its detail page show the same path.
/// </summary>
/// <remarks>
/// A pruned progression tree (low-support nodes dropped, fan-out capped) walked greedily: the most
/// popular child at each step, ties by deepest subtree, then wins, then item id, stopping once the
/// next step's parent-relative pick rate dips below <see cref="ItemPathProbThreshold"/>.
/// </remarks>
internal static class ChampionBuildPathAnalyzer
{
    public const int ItemPathMaxDepth = 6;
    public const double ItemPathProbThreshold = 0.20;
    public const int BuildTreeMaxDepth = 6;
    public const int BuildTreeMaxChildrenPerNode = 6;
    public const int BuildTreeMinGames = 2;
    public const double BuildTreeMinPickRate = 0.10;

    /// <summary>
    /// One observed progression in a slice: the <c>BuildItem1..6</c> tail of a
    /// <see cref="Data.Entities.ChampionDimBuild"/> with its games and wins. <c>BuildItem0</c> and the
    /// keystone are slice-level and live on the caller.
    /// </summary>
    public readonly record struct BuildSequence(
        int BuildItem1,
        int BuildItem2,
        int BuildItem3,
        int BuildItem4,
        int BuildItem5,
        int BuildItem6,
        int Games,
        int Wins);

    public sealed class TreeNode(int itemId)
    {
        public int ItemId { get; } = itemId;

        public int Games { get; set; }

        public int Wins { get; set; }

        public Dictionary<int, TreeNode> Children { get; } = [];
    }

    /// <summary>
    /// The pruned progression tree. Each level drops nodes below <see cref="BuildTreeMinGames"/> and
    /// below <see cref="BuildTreeMinPickRate"/> of their parent, then caps fan-out at
    /// <see cref="BuildTreeMaxChildrenPerNode"/>. <paramref name="sliceGames"/> is the root's
    /// denominator.
    /// </summary>
    public static IReadOnlyList<TreeNode> BuildItemTree(
        IReadOnlyList<BuildSequence> rows,
        int sliceGames)
    {
        var rootChildren = new Dictionary<int, TreeNode>();
        foreach (var row in rows)
        {
            var chain = new[]
            {
                row.BuildItem1, row.BuildItem2, row.BuildItem3,
                row.BuildItem4, row.BuildItem5, row.BuildItem6,
            };
            Dictionary<int, TreeNode> level = rootChildren;
            var depth = 0;
            foreach (var itemId in chain)
            {
                if (itemId <= 0 || depth >= BuildTreeMaxDepth)
                {
                    break;
                }
                if (!level.TryGetValue(itemId, out var node))
                {
                    node = new TreeNode(itemId);
                    level[itemId] = node;
                }
                node.Games += row.Games;
                node.Wins += row.Wins;
                level = node.Children;
                depth++;
            }
        }

        return PruneTreeLevel(rootChildren, sliceGames);
    }

    /// <summary>
    /// Walks the tree from <paramref name="firstItemId"/>, most popular child first (ties by deepest
    /// subtree, wins, item id), to <see cref="ItemPathMaxDepth"/> or until the next step's pick rate
    /// falls below <see cref="ItemPathProbThreshold"/>. Returns the chain plus the games and wins at
    /// its last node, which is the root when the first step fails the gate.
    /// </summary>
    public static (List<int> ItemIds, int Games, int Wins) WalkPath(
        IReadOnlyList<TreeNode> rootChildren,
        int firstItemId,
        int sliceGames,
        int sliceWins)
    {
        var root = new TreeNode(firstItemId) { Games = sliceGames, Wins = sliceWins };
        foreach (var child in rootChildren)
        {
            root.Children[child.ItemId] = child;
        }

        var path = new List<int> { firstItemId };
        var current = root;
        var finalGames = sliceGames;
        var finalWins = root.Wins;

        while (path.Count <= ItemPathMaxDepth && current.Children.Count > 0)
        {
            var best = current.Children.Values
                .OrderByDescending(node => node.Games)
                .ThenByDescending(MaxDepth)
                .ThenByDescending(node => node.Wins)
                .ThenBy(node => node.ItemId)
                .First();
            var probability = current.Games == 0 ? 0d : (double)best.Games / current.Games;
            if (probability < ItemPathProbThreshold)
            {
                break;
            }
            path.Add(best.ItemId);
            finalGames = best.Games;
            finalWins = best.Wins;
            current = best;
        }

        return (path, finalGames, finalWins);
    }

    /// <summary>
    /// Converts a node and its subtree to the read model, pick rates relative to
    /// <paramref name="parentGames"/>. Shared so the champion page and the composition recommender
    /// serialize the tree identically.
    /// </summary>
    public static BuildTreeNodeReadModel ToReadModel(TreeNode node, int parentGames)
        => new()
        {
            ItemId = node.ItemId,
            Games = node.Games,
            Wins = node.Wins,
            PickRate = RateMath.Rate(node.Games, parentGames),
            Children = node.Children.Values
                .OrderByDescending(child => child.Games)
                .ThenByDescending(child => child.Wins)
                .ThenBy(child => child.ItemId)
                .Select(child => ToReadModel(child, node.Games))
                .ToList()
        };

    private static IReadOnlyList<TreeNode> PruneTreeLevel(
        IDictionary<int, TreeNode> level,
        int parentGames)
    {
        var kept = level.Values
            .Where(node => node.Games >= BuildTreeMinGames)
            .Where(node => parentGames == 0 || (double)node.Games / parentGames >= BuildTreeMinPickRate)
            .OrderByDescending(node => node.Games)
            .ThenByDescending(node => node.Wins)
            .ThenBy(node => node.ItemId)
            .Take(BuildTreeMaxChildrenPerNode)
            .ToList();

        foreach (var node in kept)
        {
            var prunedChildren = PruneTreeLevel(node.Children, node.Games);
            node.Children.Clear();
            foreach (var child in prunedChildren)
            {
                node.Children[child.ItemId] = child;
            }
        }

        return kept;
    }

    private static int MaxDepth(TreeNode node)
    {
        if (node.Children.Count == 0)
        {
            return 0;
        }
        var best = 0;
        foreach (var child in node.Children.Values)
        {
            var d = MaxDepth(child);
            if (d > best)
            {
                best = d;
            }
        }
        return 1 + best;
    }
}
