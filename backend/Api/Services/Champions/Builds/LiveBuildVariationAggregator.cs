using Core.Lol.Spells;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Composition;

namespace TrueMain.Services.Champions.Builds;

/// <summary>
/// Folds raw participant facts into the champion page's shape (builds, each with a core and its
/// variations, plus the item tree) for matchup-scoped pages: the offline aggregates carry no
/// opponent dimension. Pure, so the arithmetic is testable without a database.
/// </summary>
/// <remarks>
/// <para>
/// The core is the most common value of each dimension within the slice folded, never assumed,
/// so the page cannot show a core that none of the variations beside it support.
/// </para>
/// <para>
/// No sample floor: most matchup slices are thin, so every variation carries its own game count
/// and the caller shows it. The honest answer to a thin sample is to show how thin it is, not to
/// hide or silently widen it.
/// </para>
/// </remarks>
internal static class LiveBuildVariationAggregator
{
    /// <summary>Variations listed per dimension — <see cref="ChampionBuildDisplayCaps.MaxVariations"/>.</summary>
    private const int MaxVariations = ChampionBuildDisplayCaps.MaxVariations;

    /// <summary>Core path depth: the first completed legendaries that define a build.</summary>
    private const int CorePathLength = 3;

    /// <summary>Builds listed for a slice, most played first — <see cref="ChampionBuildDisplayCaps.MaxBuilds"/>.</summary>
    private const int MaxBuilds = ChampionBuildDisplayCaps.MaxBuilds;

    public static IReadOnlyList<ChampionBuildReadModel> Aggregate(IReadOnlyList<CompositionParticipantFacts> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        if (facts.Count == 0)
        {
            return [];
        }

        var sliceGames = facts.Count;

        // Keyed like the aggregate path: first completed item and keystone. Facts missing either still
        // count in sliceGames, so pick rates describe the whole slice.
        return facts
            .Where(fact => fact.BuildItems.Count > 0 && fact.RunePage is not null)
            .GroupBy(fact => (FirstItemId: fact.BuildItems[0], fact.RunePage!.PrimaryKeystoneId))
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.FirstItemId)
            .Take(MaxBuilds)
            .Select(group => BuildFor(group.Key.FirstItemId, group.Key.PrimaryKeystoneId, [.. group], sliceGames))
            .ToList();
    }

    private static ChampionBuildReadModel BuildFor(
        int firstItemId,
        int keystoneId,
        IReadOnlyList<CompositionParticipantFacts> facts,
        int sliceGames)
    {
        var games = facts.Count;
        var wins = facts.Count(fact => fact.Win);

        var runePages = TopVariations(
            facts.Where(fact => fact.RunePage is not null),
            fact => fact.RunePage!,
            games,
            (page, groupGames, groupWins, denominator) => ToRunePage(page, groupGames, groupWins, denominator));

        var boots = TopVariations(
            facts.Where(fact => fact.BootsItemId > 0),
            fact => fact.BootsItemId,
            games,
            (itemId, groupGames, groupWins, denominator) => ToItemSet([itemId], groupGames, groupWins, denominator));

        var starters = TopVariations(
            facts.Where(fact => fact.StarterItems.Count > 0),
            fact => new ItemList(fact.StarterItems),
            games,
            (items, groupGames, groupWins, denominator) => ToItemSet(items.Items, groupGames, groupWins, denominator));

        var spells = TopVariations(
            facts.Where(fact => fact.Spell1Id > 0 && fact.Spell2Id > 0),
            fact => new SummonerSpellPair(fact.Spell1Id, fact.Spell2Id).OrderedForDisplay(),
            games,
            (pair, groupGames, groupWins, denominator) => new BuildSummonerSpellsReadModel
            {
                Spell1Id = pair.Spell1Id,
                Spell2Id = pair.Spell2Id,
                Games = groupGames,
                PickRate = RateMath.Rate(groupGames, denominator),
                WinRate = RateMath.Rate(groupWins, groupGames),
            });

        var skillOrders = TopVariations(
            facts.Where(fact => !string.IsNullOrEmpty(fact.SkillOrderKey)),
            fact => fact.SkillOrderKey,
            games,
            (key, groupGames, groupWins, denominator) => new BuildSkillOrderReadModel
            {
                // The dimension table's '-' separated key, split as ChampionBuildsQueryService splits it.
                Sequence = key.Split('-', StringSplitOptions.RemoveEmptyEntries),
                Games = groupGames,
                PickRate = RateMath.Rate(groupGames, denominator),
                WinRate = RateMath.Rate(groupWins, groupGames),
            });

        var itemPaths = TopVariations(
            facts.Where(fact => fact.BuildItems.Count > 0),
            fact => new ItemList([.. fact.BuildItems.Take(CorePathLength)]),
            games,
            (items, groupGames, groupWins, denominator) => new BuildItemPathReadModel
            {
                ItemIds = items.Items,
                Games = groupGames,
                PickRate = RateMath.Rate(groupGames, denominator),
                WinRate = RateMath.Rate(groupWins, groupGames),
            });

        return new ChampionBuildReadModel
        {
            FirstItemId = firstItemId,
            PrimaryKeystoneId = keystoneId,
            Games = games,
            // Against the whole slice, so a matchup's builds add up to how much of it they cover.
            PickRate = RateMath.Rate(games, sliceGames),
            WinRate = RateMath.Rate(wins, games),
            Core = new BuildCoreReadModel
            {
                // Recomputed here, so a matchup slice moves the core with it.
                ItemPath = itemPaths.FirstOrDefault(),
                Boots = boots.FirstOrDefault(),
                StarterItems = starters.FirstOrDefault(),
                SummonerSpells = spells.FirstOrDefault(),
                SkillOrder = skillOrders.FirstOrDefault(),
                RunePage = runePages.FirstOrDefault(),
            },
            RunePages = runePages,
            Variations = new BuildVariationsReadModel
            {
                Boots = boots,
                StarterItems = starters,
                SummonerSpells = spells,
                SkillOrder = skillOrders,
            },
            BuildTree = BuildTree(facts, games),
        };
    }

    private static IReadOnlyList<BuildTreeNodeReadModel> BuildTree(
        IReadOnlyList<CompositionParticipantFacts> facts,
        int games)
    {
        // The tree builder takes observed progressions with their games and wins, as the aggregate path
        // feeds it from champion_dim_builds; grouping identical chains reproduces that input.
        var sequences = facts
            .Where(fact => fact.BuildItems.Count > 1)
            .GroupBy(fact => new ItemList([.. fact.BuildItems.Skip(1).Take(ChampionBuildPathAnalyzer.BuildTreeMaxDepth)]))
            .Select(group => new ChampionBuildPathAnalyzer.BuildSequence(
                ItemAt(group.Key.Items, 0),
                ItemAt(group.Key.Items, 1),
                ItemAt(group.Key.Items, 2),
                ItemAt(group.Key.Items, 3),
                ItemAt(group.Key.Items, 4),
                ItemAt(group.Key.Items, 5),
                group.Count(),
                group.Count(fact => fact.Win)))
            .ToList();

        return
        [
            .. ChampionBuildPathAnalyzer
                .BuildItemTree(sequences, games)
                .Select(node => ChampionBuildPathAnalyzer.ToReadModel(node, games))
        ];
    }

    private static int ItemAt(IReadOnlyList<int> items, int index) => index < items.Count ? items[index] : 0;

    /// <summary>
    /// Top <see cref="MaxVariations"/> groups of one dimension, most played first, each
    /// carrying its own games so a one-game variation cannot pass for a trend.
    /// </summary>
    private static IReadOnlyList<TModel> TopVariations<TKey, TModel>(
        IEnumerable<CompositionParticipantFacts> eligible,
        Func<CompositionParticipantFacts, TKey> keySelector,
        int denominator,
        Func<TKey, int, int, int, TModel> toModel)
        where TKey : notnull
    {
        return
        [
            .. eligible
                .GroupBy(keySelector)
                .Select(group => new
                {
                    group.Key,
                    Games = group.Count(),
                    Wins = group.Count(fact => fact.Win),
                })
                .OrderByDescending(group => group.Games)
                .ThenByDescending(group => group.Wins)
                .Take(MaxVariations)
                .Select(group => toModel(group.Key, group.Games, group.Wins, denominator))
        ];
    }

    private static BuildRunePageReadModel ToRunePage(
        CompositionRunePageFacts page,
        int games,
        int wins,
        int denominator) => new()
        {
            PrimaryStyleId = page.PrimaryStyleId,
            PrimaryKeystoneId = page.PrimaryKeystoneId,
            PrimaryPerk1Id = page.PrimaryPerk1Id,
            PrimaryPerk2Id = page.PrimaryPerk2Id,
            PrimaryPerk3Id = page.PrimaryPerk3Id,
            SecondaryStyleId = page.SecondaryStyleId,
            SecondaryPerk1Id = page.SecondaryPerk1Id,
            SecondaryPerk2Id = page.SecondaryPerk2Id,
            StatOffense = page.StatOffense,
            StatFlex = page.StatFlex,
            StatDefense = page.StatDefense,
            Games = games,
            PickRate = RateMath.Rate(games, denominator),
            WinRate = RateMath.Rate(wins, games),
        };

    private static BuildItemSetReadModel ToItemSet(
        IReadOnlyList<int> itemIds,
        int games,
        int wins,
        int denominator) => new()
        {
            ItemIds = itemIds,
            Games = games,
            PickRate = RateMath.Rate(games, denominator),
            WinRate = RateMath.Rate(wins, games),
        };

    /// <summary>
    /// Value-equality wrapper over an item list, so grouping keys on the sequence rather
    /// than on the list instance.
    /// </summary>
    private readonly record struct ItemList(IReadOnlyList<int> Items)
    {
        public bool Equals(ItemList other) => Items.SequenceEqual(other.Items);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var item in Items)
            {
                hash.Add(item);
            }

            return hash.ToHashCode();
        }
    }
}
