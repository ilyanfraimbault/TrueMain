using Core.Lol.Map;
using Core.Lol.Ranking;
using Core.Options;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Builds;

public sealed class ChampionBuildsQueryService(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsListOptions,
    IChampionReadCache cache)
{
    /// <summary>
    /// The top builds of a champion at a patch and position, each keyed by (first completed item,
    /// primary keystone) with the four UI sections: core, variations, build tree, rune pages.
    /// <see langword="null"/> when the champion has no aggregated data on the active queue (404).
    /// </summary>
    /// <param name="scope">
    /// The slice to build. A null <see cref="ChampionScope.Patch"/> resolves the newest patch whose
    /// lane holds <c>ChampionsList:MinDefaultPatchGames</c>, or the player's floor under a player
    /// narrowing; a null <see cref="ChampionScope.Position"/> resolves the dominant position, and
    /// <see cref="LanePositions.AllPositions"/> folds every position (player-scoped callers only). A
    /// narrow <see cref="ChampionScope.EloBracket"/> recomputes from the selected tiers and reports
    /// its <see cref="ChampionResponse.EloCoverage"/>. <see cref="ChampionPopulation.Everyone"/>
    /// widens the build from the champion's mains to every tracked player.
    /// </param>
    /// <param name="player">
    /// Optional player narrowing: every aggregate is then computed from that player's games only.
    /// <see cref="ChampionBuildsScope.MinGames"/> only prefers a patch with enough games, it does not
    /// gate: a thinly played champion still returns a low-confidence build. Only a total absence of
    /// data yields <see langword="null"/>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    public Task<ChampionResponse?> GetAsync(
        ChampionScope scope,
        ChampionBuildsScope? player = null,
        CancellationToken ct = default)
        // Not a cheap read: it loads the scope's patterns and walks the build tree for every tab. The
        // player narrowing is part of the key because it narrows the rows.
        => cache.GetOrComputeAsync(
            $"champions:builds:{scope.CacheToken()}:{player?.CacheToken() ?? "default"}",
            token => ComputeAsync(scope, player, token),
            ct);

    private async Task<ChampionResponse?> ComputeAsync(
        ChampionScope scope,
        ChampionBuildsScope? player,
        CancellationToken ct)
    {
        var truemainsOnly = scope.Population == ChampionPopulation.Truemains;
        // An unrecognised value resolves to an empty, non-null set that matches nothing, never every tier.
        var bracketFilter = EloBracket.ResolveFilterOrEmpty(scope.EloBracket);
        var resolvedBracket = scope.EloBracket ?? EloBracket.All;
        var isAllBracket = bracketFilter is null;

        var scopes = await ChampionScopeLoader.LoadAsync(
            db, (int)options.Value.QueueId, scope.ChampionId, scope.Patch, scope.Position, ct,
            riotAccountId: player?.RiotAccountId,
            platformId: player?.PlatformId,
            minGames: player?.MinGames,
            eloBrackets: bracketFilter,
            truemainsOnly: truemainsOnly,
            defaultPatchMinGames: championsListOptions.Value.MinDefaultPatchGames);
        if (scopes is null)
        {
            return null;
        }

        var scopeIds = scopes.Select(s => s.Id).ToList();
        var rows = await FetchRowsAsync(scopeIds, ct);
        var totalGames = rows.Sum(row => row.Games);
        var totalWins = rows.Sum(row => row.Wins);

        // Coverage denominator: games across every bracket at the same patch and position. ALL already
        // spans them (coverage 1); a narrow bracket re-sums the scope totals without the bracket filter.
        var allPositions = string.Equals(scope.Position, LanePositions.AllPositions, StringComparison.Ordinal);
        var allBracketGames = isAllBracket
            ? totalGames
            : await CountAllBracketGamesAsync(
                scopes[0], allPositions, player?.RiotAccountId, player?.PlatformId, truemainsOnly, ct);
        var coverage = RateMath.Rate(totalGames, allBracketGames);

        // A champion the profile lists as a main must never dead-end on click: whatever aggregate the
        // player has renders, flagged low-confidence via MinSampleMet when thin. A genuine 404 still
        // comes from an absent scope above.
        var resolvedPatch = scopes.First().GameVersion;
        // The slice spans several positions under ALL, so no single scope names it.
        var resolvedPosition = allPositions ? LanePositions.AllPositions : scopes.First().Position;

        ChampionResponse BuildResponse(IReadOnlyList<ChampionBuildReadModel> builds) => new()
        {
            ChampionId = scope.ChampionId,
            Patch = resolvedPatch,
            Position = resolvedPosition,
            EloBracket = resolvedBracket,
            EloCoverage = coverage,
            MinSampleMet = totalGames >= championsListOptions.Value.MinBuildSampleGames,
            TotalGames = totalGames,
            TotalWins = totalWins,
            Builds = builds
        };

        if (totalGames == 0 || rows.Count == 0)
        {
            return BuildResponse([]);
        }

        var perGroupAggregates = ChampionBuildDistributions.Fold(rows, totalGames);
        if (perGroupAggregates.Count == 0)
        {
            return BuildResponse([]);
        }

        var spellIds = UniqueIds(perGroupAggregates.SelectMany(ga => ga.TopSpells.Select(t => t.Id)));
        var skillIds = UniqueIds(perGroupAggregates.SelectMany(ga => ga.TopSkills.Select(t => t.Id)));
        var starterIds = UniqueIds(perGroupAggregates.SelectMany(ga => ga.TopStarters.Select(t => t.Id)));
        var runeIds = UniqueIds(perGroupAggregates.SelectMany(ga => ga.TopRunes.Select(t => t.Id)));

        var dimSpellPairs = await db.ChampionDimSpellPairs.AsNoTracking()
            .Where(dim => spellIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, ct);
        var dimSkillOrders = await db.ChampionDimSkillOrders.AsNoTracking()
            .Where(dim => skillIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, ct);
        var dimStarterItems = await db.ChampionDimStarterItems.AsNoTracking()
            .Where(dim => starterIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, ct);
        var dimRunePages = await db.ChampionDimRunePages.AsNoTracking()
            .Where(dim => runeIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, ct);

        var builds = perGroupAggregates
            .Select(ga => ChampionBuildDistributions.Materialize(
                ga, totalGames,
                dimSpellPairs, dimSkillOrders, dimStarterItems, dimRunePages))
            .ToList();

        return BuildResponse(builds);
    }

    /// <summary>
    /// Total games across every bracket for the same resolved scope as <paramref name="reference"/>
    /// (every position when <paramref name="allPositions"/>), on the loader's account filter, so the
    /// denominator matches the numerator's population. Scope totals only, no pattern join.
    /// </summary>
    private async Task<int> CountAllBracketGamesAsync(
        ChampionAggregateScope reference,
        bool allPositions,
        Guid? riotAccountId,
        string? platformId,
        bool truemainsOnly,
        CancellationToken ct)
        => await db.ChampionAggregateScopes
            .AsNoTracking()
            .WithBuilds(db)
            .WhereChampionScope(
                reference.ChampionId,
                reference.QueueId,
                riotAccountId,
                reference.GameVersion,
                platformId,
                allPositions ? null : reference.Position,
                // Same population as the numerator, or a mains-only slice is compared against everyone.
                truemainsOnly: truemainsOnly)
            .SumAsync(s => s.Games, ct);

    private async Task<IReadOnlyList<ChampionBuildDistributions.ChampionPatternEnrichedRow>> FetchRowsAsync(
        IReadOnlyList<Guid> scopeIds,
        CancellationToken ct)
    {
        // EF cannot construct a positional record inside a join projection: anonymous type first, record
        // after materialisation.
        var raw = await db.ChampionAggregatePatterns
            .AsNoTracking()
            .Where(pattern => scopeIds.Contains(pattern.ScopeId))
            .Join(
                db.ChampionDimBuilds.AsNoTracking(),
                pattern => pattern.BuildId,
                build => build.Id,
                (pattern, build) => new { Pattern = pattern, Build = build })
            .Join(
                db.ChampionDimRunePages.AsNoTracking(),
                joined => joined.Pattern.RunePageId,
                rune => rune.Id,
                (joined, rune) => new
                {
                    joined.Pattern.SpellPairId,
                    joined.Pattern.SkillOrderId,
                    joined.Pattern.StarterItemsId,
                    joined.Pattern.RunePageId,
                    joined.Build.BuildItem0,
                    joined.Build.BuildItem1,
                    joined.Build.BuildItem2,
                    joined.Build.BuildItem3,
                    joined.Build.BuildItem4,
                    joined.Build.BuildItem5,
                    joined.Build.BuildItem6,
                    joined.Build.BootsItemId,
                    rune.PrimaryKeystoneId,
                    joined.Pattern.Games,
                    joined.Pattern.Wins
                })
            .Where(row => row.BuildItem0 > 0 && row.PrimaryKeystoneId > 0)
            .ToListAsync(ct);

        return raw
            .Select(row => new ChampionBuildDistributions.ChampionPatternEnrichedRow(
                row.SpellPairId,
                row.SkillOrderId,
                row.StarterItemsId,
                row.RunePageId,
                row.BuildItem0,
                row.BuildItem1,
                row.BuildItem2,
                row.BuildItem3,
                row.BuildItem4,
                row.BuildItem5,
                row.BuildItem6,
                row.BootsItemId,
                row.PrimaryKeystoneId,
                row.Games,
                row.Wins))
            .ToList();
    }

    private static List<Guid> UniqueIds(IEnumerable<Guid> source)
        => source.Distinct().ToList();
}
