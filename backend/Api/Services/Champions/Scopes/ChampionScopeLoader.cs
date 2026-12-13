using Core.Lol.Map;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// Two-pass loader of the <see cref="ChampionAggregateScope"/> rows matching a champion, patch and
/// position: the first pass resolves the dominant patch and position when unspecified, the second
/// re-queries with them pinned in SQL via <c>WhereChampionScope</c>.
/// </summary>
/// <remarks>
/// A <c>riotAccountId</c> narrows to one player's games; every other step is identical, since the
/// aggregate stores one scope row per (account, champion, patch, platform, queue, position).
/// <see cref="LanePositions.AllPositions"/> skips the dominant-position pick and keeps every
/// position at the resolved patch, for the player page's "All positions".
/// </remarks>
internal static class ChampionScopeLoader
{
    public static async Task<IReadOnlyList<ChampionAggregateScope>?> LoadAsync(
        TrueMainDbContext db,
        int queueId,
        int championId,
        string? patch, // canonical, as ChampionScope.Patch holds it; null resolves it
        string? position,
        CancellationToken ct,
        Guid? riotAccountId = null,
        string? platformId = null,
        int? minGames = null,
        IReadOnlyCollection<string>? eloBrackets = null,
        bool truemainsOnly = true,
        int defaultPatchMinGames = 0)
    {
        var allPositions = string.Equals(position, LanePositions.AllPositions, StringComparison.Ordinal);
        var requestedPosition = allPositions ? null : position;

        var baseQuery = db.ChampionAggregateScopes
            .AsNoTracking()
            .WithBuilds(db)
            .WhereChampionScope(
                championId, queueId, riotAccountId, patch, platformId, requestedPosition,
                // The resolution pass stands on the pinned pass's population: resolving over mains and reading
                // over everyone (or the reverse) can land on a patch the second pass holds nothing for.
                truemainsOnly: truemainsOnly);

        var resolutionRows = await baseQuery
            .Select(scope => new ScopeResolutionRow(scope.GameVersion, scope.Position, scope.Games))
            .ToListAsync(ct);
        if (resolutionRows.Count == 0)
        {
            return null;
        }

        // An explicit patch still wins over every default below.
        var selectedPatch = !string.IsNullOrWhiteSpace(patch)
            ? patch
            : ResolveDefaultPatch(resolutionRows, allPositions, minGames, defaultPatchMinGames);
        if (string.IsNullOrWhiteSpace(selectedPatch))
        {
            return null;
        }

        var effectivePosition = string.IsNullOrWhiteSpace(position)
            ? ChampionAggregateScopeResolver.ResolveDominantPosition(
                resolutionRows
                    .Where(row => string.Equals(row.GameVersion, selectedPatch, StringComparison.Ordinal))
                    .Select(row => (row.Position, row.Games)))
            : requestedPosition;

        // Patch and position resolve bracket-agnostically above, so switching bracket never shifts them;
        // the bracket filters only the final slice.
        var scopedScopes = await db.ChampionAggregateScopes
            .AsNoTracking()
            .WithBuilds(db)
            .WhereChampionScope(
                championId,
                queueId,
                riotAccountId,
                selectedPatch,
                platformId,
                string.IsNullOrWhiteSpace(effectivePosition) ? null : effectivePosition,
                eloBrackets,
                truemainsOnly)
            .ToListAsync(ct);

        return scopedScopes.Count == 0 ? null : scopedScopes;
    }

    /// <summary>
    /// The patch a request without one is served on. An explicit patch never reaches here.
    /// </summary>
    private static string? ResolveDefaultPatch(
        IReadOnlyList<ScopeResolutionRow> resolutionRows,
        bool allPositions,
        int? minGames,
        int defaultPatchMinGames)
    {
        // Across every position the floor is on the patch's whole total, not on its
        // busiest position: that total is the slice the page will render.
        var rows = resolutionRows
            .Select(row => (row.GameVersion, allPositions ? LanePositions.AllPositions : row.Position, row.Games))
            .ToList();

        // Player-scoped views prefer the latest patch where the player has enough games, not the global
        // latest. A preference, not a gate: with no patch clearing the floor, the latest with any games
        // still renders a thin build rather than a 404.
        if (minGames is { } floor)
        {
            return ChampionAggregateScopeResolver.ResolveLatestPatchAboveFloor(rows, floor)
                ?? ChampionAggregateScopeResolver.ResolvePatchVersion(
                    resolutionRows.Select(row => row.GameVersion), null);
        }

        // The public page: a patch released hours ago prunes the build tree to a stub while the previous
        // one sits settled beside it, which the site-wide servable bar cannot see for one champion.
        // Resolved over the slice's population and bracket-agnostically, like the rest of this pass.
        return ChampionAggregateScopeResolver.ResolveFilledPatch(rows, defaultPatchMinGames);
    }

    private sealed record ScopeResolutionRow(string GameVersion, string Position, int Games);
}
