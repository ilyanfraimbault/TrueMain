using Core.Lol.Patches;
using Data;
using Data.Entities;
using Data.ItemContext;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.ItemRoutes;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Builds;

/// <summary>
/// Serves the situational build context to the champion page and the matchup tool. The fold already
/// decided every class, finding and rate, so this reads one range of
/// <c>champion_item_context_verdicts</c> and projects it.
/// </summary>
/// <remarks>
/// <para>
/// No rank parameter: the verdicts have no elo dimension (a situation is far rarer than a
/// champion, and splitting by rank would starve the buckets), so an <c>eloBracket</c> here would
/// silently do nothing. The response says <c>allRanks</c>, and the card tells the reader.
/// </para>
/// <para>
/// Not re-sliced by a pinned <c>?vs=</c> either: verdicts are not folded per opponent, so the card
/// carries the scope it was computed on rather than being hidden or re-labelled.
/// </para>
/// </remarks>
public sealed class ChampionItemContextQueryService(
    TrueMainDbContext db,
    ItemRouteQueryService routes,
    IChampionReadCache cache)
{
    /// <summary>
    /// The situational build context of a champion at a position: one verdict per item the slice's
    /// builds reach, read straight from <c>champion_item_context_verdicts</c>.
    /// </summary>
    /// <remarks>
    /// The patch is optional: omitted, the newest patch with verdicts is served, so a page whose patch
    /// filter has not settled still gets an answer. A slice with no verdicts returns an empty list.
    /// </remarks>
    public async Task<ChampionItemContextResponse> GetAsync(ChampionScope scope, CancellationToken ct = default)
    {
        var championId = scope.ChampionId;
        var position = scope.RequiredPosition;
        var response = await cache.GetOrComputeAsync(
            $"champions:item-context:{scope.CacheToken()}",
            token => ComputeAsync(scope, token),
            ct);

        if (response.Patch is null || response.Items.Count == 0)
        {
            return response;
        }

        // Build paths are joined outside the cached verdicts: they need item metadata, whose outage must
        // not be cached as a champion without paths.
        var paths = await routes.GetAsync(championId, position, response.Patch, ct);
        return response with
        {
            Routes = [.. response.Items
                .Where(item => item.Slot is ItemContextSlot.Build or ItemContextSlot.Boots)
                .Select(item => item.ItemId)
                .Distinct()
                .Select(paths.ReadModel)
                .Where(route => route.Steps.Count > 0)],
        };
    }

    private async Task<ChampionItemContextResponse> ComputeAsync(ChampionScope scope, CancellationToken ct)
    {
        var championId = scope.ChampionId;
        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;

        var scoped = db.ChampionItemContextVerdicts
            .AsNoTracking()
            .Where(verdict => verdict.ChampionId == championId && verdict.Position == position);

        // Resolving the patch lets the page ask before its filter settles, and the desktop item-set import
        // relies on it (it sends none). Picked as a version, never as the stored string: "16.9" sorts above
        // "16.21" lexically.
        var servedPatch = normalizedPatch ?? NewestPatch(await scoped
            .Select(verdict => verdict.Patch)
            .Distinct()
            .ToListAsync(ct));

        if (string.IsNullOrEmpty(servedPatch))
        {
            return new ChampionItemContextResponse
            {
                ChampionId = championId,
                Position = position,
                Patch = normalizedPatch,
                Items = [],
            };
        }

        var verdicts = await scoped
            .Where(verdict => verdict.Patch == servedPatch)
            .OrderByDescending(verdict => verdict.PickRate)
            .ToListAsync(ct);

        return new ChampionItemContextResponse
        {
            ChampionId = championId,
            Position = position,
            Patch = servedPatch,
            Items = [.. verdicts.Select(ToReadModel)],
        };
    }

    private static string? NewestPatch(IEnumerable<string> patches)
        => patches
            .Select(raw => PatchVersion.TryParse(raw, out var version) ? (Raw: raw, Version: version) : default)
            .Where(entry => entry.Raw is not null)
            .OrderByDescending(entry => entry.Version)
            .Select(entry => entry.Raw)
            .FirstOrDefault();

    private static ChampionItemContextItemReadModel ToReadModel(ChampionItemContextVerdict verdict)
        => new()
        {
            Slot = verdict.Slot,
            ParentItemId = verdict.ParentItemId,
            ItemId = verdict.ItemId,
            Class = verdict.Class,
            Games = verdict.Games,
            BranchGames = verdict.BranchGames,
            PickRate = verdict.PickRate,
            WinRate = verdict.Games > 0 ? verdict.Wins / (double)verdict.Games : null,
            PatchWindow = verdict.PatchWindow,
            Axes = [.. verdict.Axes.Select(ToReadModel)],
        };

    private static ChampionItemContextAxisReadModel ToReadModel(ItemContextAxisFinding finding)
        => new()
        {
            Axis = finding.Axis,
            Bucket = finding.Bucket,
            DraftTime = ItemContextAxes.IsDraftTime(finding.Axis),
            GamesIn = finding.GamesIn,
            TotalIn = finding.TotalIn,
            GamesOut = finding.GamesOut,
            TotalOut = finding.TotalOut,
            RateIn = finding.RateIn,
            RateOut = finding.RateOut,
            Lift = finding.Lift,
            PatchWindow = finding.PatchWindow,
        };
}
