using Core.Lol.Spells;
using Data;
using Data.BuildFacts;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.Services.Champions.Composition;

namespace TrueMain.Services.Champions.Builds;

/// <summary>
/// Turns a selected set of participants into build facts (items, boots, starters, spells, skill
/// order, rune page) with the champion-page aggregation's own primitives, so every live build
/// path reads a game identically: a game must not mean two builds depending on which feature
/// selected it.
/// </summary>
public sealed class ParticipantBuildFactsLoader(
    TrueMainDbContext db,
    IItemMetadataProvider itemMetadataProvider)
{
    /// <summary>
    /// Loads facts for <paramref name="keys"/>, keeping the caller's order.
    /// </summary>
    /// <param name="keys">
    /// The selected participants, in fold order. Not cosmetic: the aggregators break exact ties on
    /// insertion order, so a caller that ranks its games must pass them ranked.
    /// </param>
    /// <param name="championId">Champion the facts are about (re-identifies the rows).</param>
    /// <param name="position">Position the facts are about.</param>
    /// <param name="weightFor">
    /// Per-participant vote multiplier, or null for an unweighted fold.
    /// </param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<List<CompositionParticipantFacts>> LoadAsync(
        IReadOnlyList<ParticipantKey> keys,
        int championId,
        string position,
        Func<ParticipantKey, double>? weightFor,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (keys.Count == 0)
        {
            return [];
        }

        var rankByKey = new Dictionary<ParticipantKey, int>(keys.Count);
        foreach (var key in keys)
        {
            rankByKey.TryAdd(key, rankByKey.Count);
        }

        var matchIds = keys.Select(key => key.MatchId).Distinct().ToList();

        // Champion and position re-identify the rows without a tuple IN: at most one row per match can
        // match both, and the key set drops any stray leftover.
        var rows = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId)
                && p.ChampionId == championId
                && p.TeamPosition == position)
            .Join(
                db.Matches.AsNoTracking(),
                p => p.MatchId,
                m => m.Id,
                (p, m) => new ParticipantBuildRow(
                    p.MatchId,
                    p.ParticipantId,
                    p.Win,
                    m.GameVersion,
                    FinalInventory.Of(p.Item0, p.Item1, p.Item2, p.Item3, p.Item4, p.Item5, p.RoleBoundItemId),
                    p.ItemEvents,
                    p.SkillEvents,
                    p.Summoner1Id,
                    p.Summoner2Id,
                    p.PrimaryStyleId,
                    p.SubStyleId,
                    p.PerksOffense,
                    p.PerksFlex,
                    p.PerksDefense))
            .ToListAsync(ct);

        rows.RemoveAll(row => !rankByKey.ContainsKey(new ParticipantKey(row.MatchId, row.ParticipantId)));
        rows.Sort((left, right) => rankByKey[new ParticipantKey(left.MatchId, left.ParticipantId)]
            .CompareTo(rankByKey[new ParticipantKey(right.MatchId, right.ParticipantId)]));

        var selectedKeys = rankByKey.Keys.ToHashSet();
        var runePages = await LoadRunePagesAsync(matchIds, selectedKeys, ct);

        // Once per distinct patch rather than per row: even a cached provider call costs an async state
        // machine per await.
        var itemMetadataByGameVersion = await LoadItemMetadataAsync(rows, ct);

        var facts = new List<CompositionParticipantFacts>(rows.Count);
        foreach (var row in rows)
        {
            var key = new ParticipantKey(row.MatchId, row.ParticipantId);
            var weight = weightFor?.Invoke(key) ?? 1d;
            var itemMetadata = itemMetadataByGameVersion[row.GameVersion];
            runePages.TryGetValue(key, out var selections);

            var spellPair = new SummonerSpellPair(row.Summoner1Id, row.Summoner2Id).Canonical();
            var runePage = BuildRunePageFacts(
                row.PrimaryStyleId, row.SubStyleId,
                row.PerksOffense, row.PerksFlex, row.PerksDefense, selections);

            if (itemMetadata is null)
            {
                // No metadata for this patch: the item dimensions abstain, everything else still votes.
                facts.Add(new CompositionParticipantFacts
                {
                    Win = row.Win,
                    SimilarityWeight = weight,
                    Spell1Id = spellPair.Spell1Id,
                    Spell2Id = spellPair.Spell2Id,
                    SkillOrderKey = SkillOrderBuilder.Build(row.SkillEvents),
                    RunePage = runePage,
                });
                continue;
            }

            var starterAnalysis = StarterItemAnalyzer.Analyze(row.ItemEvents, row.FinalItems, itemMetadata);

            facts.Add(new CompositionParticipantFacts
            {
                Win = row.Win,
                SimilarityWeight = weight,
                BuildItems = FinalBuildResolver.Resolve(
                    row.ItemEvents, row.FinalItems, starterAnalysis.Items, itemMetadata),
                BootsItemId = BootsResolver.Resolve(
                    row.ItemEvents, row.FinalItems, starterAnalysis.Items, itemMetadata),
                StarterItems = starterAnalysis.Items,
                Spell1Id = spellPair.Spell1Id,
                Spell2Id = spellPair.Spell2Id,
                SkillOrderKey = SkillOrderBuilder.Build(row.SkillEvents),
                RunePage = runePage,
            });
        }

        return facts;
    }

    /// <summary>
    /// Item metadata of every patch in <paramref name="rows"/>, by game version. Null values are kept,
    /// so a patch with no data stays a known "no metadata" answer rather than a missing key.
    /// </summary>
    private async Task<Dictionary<string, IReadOnlyDictionary<int, ItemMetadata>?>> LoadItemMetadataAsync(
        List<ParticipantBuildRow> rows,
        CancellationToken ct)
    {
        var metadataByGameVersion = new Dictionary<string, IReadOnlyDictionary<int, ItemMetadata>?>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (metadataByGameVersion.ContainsKey(row.GameVersion))
            {
                continue;
            }

            // Item-less facts when the item data is down: the read degrades, it does not fail.
            metadataByGameVersion[row.GameVersion] = (await itemMetadataProvider.GetItemsAsync(row.GameVersion, ct)).Value;
        }

        return metadataByGameVersion;
    }

    /// <summary>
    /// The ordered perk selections of the selected participants by (match, participant), with the
    /// primary/sub style split the pattern aggregation uses.
    /// </summary>
    private async Task<Dictionary<ParticipantKey, List<PerkSelectionRow>>> LoadRunePagesAsync(
        List<string> matchIds,
        HashSet<ParticipantKey> selectedKeys,
        CancellationToken ct)
    {
        // Match ids crossed with participant slots is a rectangle, not an exact filter (a slot selected
        // in one match matches it in every other); the in-memory pass makes the result exact, this only
        // narrows the read.
        var selectedParticipantIds = selectedKeys.Select(key => key.ParticipantId).Distinct().ToList();

        var selections = await PerkSelectionsQuery(db, matchIds, selectedParticipantIds).ToListAsync(ct);

        return selections
            .Where(selection => selectedKeys.Contains(new ParticipantKey(selection.MatchId, selection.ParticipantId)))
            .GroupBy(selection => new ParticipantKey(selection.MatchId, selection.ParticipantId))
            .ToDictionary(group => group.Key, group => group.OrderBy(row => row.SelectionIndex).ToList());
    }

    /// <summary>
    /// The query behind <see cref="LoadRunePagesAsync"/>, exposed so a test can assert the slot filter
    /// reaches SQL: dropping it multiplies the rows read by ten.
    /// </summary>
    internal static IQueryable<PerkSelectionRow> PerkSelectionsQuery(
        TrueMainDbContext db,
        IReadOnlyList<string> matchIds,
        IReadOnlyList<int> participantIds)
    {
        return db.ParticipantPerkSelections
            .AsNoTracking()
            .Where(selection => matchIds.Contains(selection.MatchId)
                && participantIds.Contains(selection.ParticipantId))
            .Join(
                db.PerkSelectionCatalogs,
                selection => selection.PerkSelectionCatalogId,
                catalog => catalog.Id,
                (selection, catalog) => new PerkSelectionRow(
                    selection.MatchId,
                    selection.ParticipantId,
                    catalog.StyleDescription,
                    catalog.SelectionIndex,
                    catalog.PerkId));
    }

    /// <summary>
    /// The full rune page from the participant's style and shard columns plus its perk selections.
    /// Null when the selections are incomplete; the rune dimension then abstains.
    /// </summary>
    private static CompositionRunePageFacts? BuildRunePageFacts(
        int primaryStyleId,
        int subStyleId,
        int perksOffense,
        int perksFlex,
        int perksDefense,
        List<PerkSelectionRow>? selections)
    {
        if (selections is null)
        {
            return null;
        }

        var primary = selections
            .Where(selection => string.Equals(selection.StyleDescription, "primaryStyle", StringComparison.OrdinalIgnoreCase))
            .Select(selection => selection.PerkId)
            .ToList();
        var secondary = selections
            .Where(selection => string.Equals(selection.StyleDescription, "subStyle", StringComparison.OrdinalIgnoreCase))
            .Select(selection => selection.PerkId)
            .ToList();

        if (primary.Count < 4 || secondary.Count < 2)
        {
            return null;
        }

        return new CompositionRunePageFacts(
            primaryStyleId,
            primary[0],
            primary[1],
            primary[2],
            primary[3],
            subStyleId,
            secondary[0],
            secondary[1],
            perksOffense,
            perksFlex,
            perksDefense);
    }

    private sealed record ParticipantBuildRow(
        string MatchId,
        int ParticipantId,
        bool Win,
        string GameVersion,
        int[] FinalItems,
        List<ItemEvent> ItemEvents,
        List<SkillEvent> SkillEvents,
        int Summoner1Id,
        int Summoner2Id,
        int PrimaryStyleId,
        int SubStyleId,
        int PerksOffense,
        int PerksFlex,
        int PerksDefense);

    internal sealed record PerkSelectionRow(
        string MatchId,
        int ParticipantId,
        string StyleDescription,
        int SelectionIndex,
        int PerkId);
}

/// <summary>Identifies one participant row: a match plus its participant slot.</summary>
public readonly record struct ParticipantKey(string MatchId, int ParticipantId);
