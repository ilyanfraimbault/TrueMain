using System.Diagnostics;
using Core.Options;
using Data;
using Data.Aggregation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// The first stage of the directory read: which patch it serves. A requested patch is taken as is;
/// otherwise the newest patch that can fill a directory, resolved once per aggregation version
/// through <see cref="IChampionReadCache"/>.
/// </summary>
/// <remarks>
/// Built by <see cref="ChampionSummariesQueryService"/> on its scoped dependencies, and logs under
/// its logger so one directory read stays on one surface.
/// </remarks>
internal sealed class ChampionDirectoryPatchResolver(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsOptions,
    IChampionReadCache cache,
    ILogger logger)
{
    // Keyed by the aggregation version like every directory entry.
    private const string ActivePatchCacheKey = "champions:summaries:active-patch";
    private const string PatchListCacheKey = "champions:summaries:patch-list";
    private const string Surface = ChampionSummariesQueryService.Surface;

    // How far back the servable walk looks before serving the newest patch anyway. Each step costs a
    // grouped pass; if the newest few are all too thin, ingestion has a problem a further fallback
    // would only hide.
    private const int MaxServableWalkBack = 4;

    public async Task<string?> ResolveActivePatchAsync(string? requestedPatch, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(requestedPatch))
        {
            // An explicit patch whose builds were purged still has its scopes; serving it would print totals
            // and tiers over empty builds, so it answers as a patch with no data.
            var purged = await db.ChampionBuildPurgedPatches
                .AsNoTracking()
                .AnyAsync(patch => patch.Patch == requestedPatch, ct);
            return purged ? null : requestedPatch;
        }

        return await cache.GetOrComputeAsync(ActivePatchCacheKey, ResolveActivePatchCoreAsync, ct);
    }

    private async Task<string?> ResolveActivePatchCoreAsync(CancellationToken ct)
    {
        var ordered = await LoadPatchesNewestFirstAsync(ct);
        return await ResolveServablePatchAsync(ordered, ct);
    }

    /// <summary>
    /// The newest patch that can fill a directory: measures the candidates' lines past the floor and
    /// hands them to <see cref="ChampionAggregateScopeResolver.ResolveServablePatch"/>.
    /// </summary>
    private async Task<string?> ResolveServablePatchAsync(
        IReadOnlyList<string> patchesNewestFirst, CancellationToken ct)
    {
        var minLines = championsOptions.Value.MinServablePatchLines;

        // Nothing to walk back to, or the bar is off: newest patch, no second query.
        if (minLines <= 0 || patchesNewestFirst.Count <= 1)
        {
            return patchesNewestFirst.FirstOrDefault();
        }

        IReadOnlyList<string> candidates = [.. patchesNewestFirst.Take(MaxServableWalkBack)];
        var linesPastFloor = await LoadLinesPastFloorAsync(candidates, ct);

        var resolved = ChampionAggregateScopeResolver.ResolveServablePatch(candidates, linesPastFloor, minLines);

        // Patch day is when this matters and when someone is looking: which patch the site is on, which
        // one it declined, and by how much. Information, not Warning: the fallback is the design working.
        if (!string.Equals(resolved, candidates.FirstOrDefault(), StringComparison.Ordinal))
        {
            logger.LogInformation(
                "{Surface} servable_patch resolved={Resolved} newest={Newest} newestLines={NewestLines} bar={Bar}",
                Surface,
                resolved,
                candidates.FirstOrDefault(),
                linesPastFloor.GetValueOrDefault(candidates.FirstOrDefault() ?? string.Empty),
                minLines);
        }

        return resolved;
    }

    /// <summary>
    /// Every patch the aggregate holds for the queue, newest first. The set only changes when a
    /// patch's first fold lands.
    /// </summary>
    public Task<IReadOnlyList<string>> GetPatchesNewestFirstAsync(CancellationToken ct)
        => LoadPatchesNewestFirstAsync(ct);

    private async Task<IReadOnlyList<string>> LoadPatchesNewestFirstAsync(CancellationToken ct)
    {
        return await cache.GetOrComputeAsync(PatchListCacheKey, LoadPatchesNewestFirstCoreAsync, ct);
    }

    private async Task<IReadOnlyList<string>> LoadPatchesNewestFirstCoreAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var distinctPatches = await db.ChampionAggregateScopes
            .AsNoTracking()
            // A patch whose builds were purged has nothing left to serve.
            .WithBuilds(db)
            .Where(scope => scope.QueueId == (int)options.Value.QueueId)
            // Mains only, and no elo clause: which patch the site serves must not move when the reader
            // changes a filter.
            .Where(scope => scope.IsMain)
            .Select(scope => scope.GameVersion)
            .Distinct()
            .ToListAsync(ct);
        sw.Stop();
        logger.LogInformation(
            "{Surface} sql=distinct_patches rows={Rows} elapsed={ElapsedMs}ms",
            Surface, distinctPatches.Count, sw.ElapsedMilliseconds);

        return ChampionAggregateScopeResolver.OrderNewestFirst(distinctPatches);
    }

    /// <summary>
    /// One grouped scan over the given patches: how many <c>(champion, lane)</c> lines each has past
    /// <c>ChampionsList:MinSampleGames</c>, what the directory would render. Read only when the
    /// active-patch entry misses, never on the hot path.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, int>> LoadLinesPastFloorAsync(
        IReadOnlyList<string> patches, CancellationToken ct)
    {
        if (patches.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        return await cache.GetOrComputeAsync(
            $"champions:summaries:lines-past-floor:{string.Join('|', patches)}",
            token => LoadLinesPastFloorCoreAsync(patches, token),
            ct);
    }

    private async Task<IReadOnlyDictionary<string, int>> LoadLinesPastFloorCoreAsync(
        IReadOnlyList<string> patches, CancellationToken ct)
    {
        // The directory's grouping minus the elo clause, and pinned to mains: switching filter must not
        // move the patch, and a patch that clears the bar only on non-main volume would serve the default
        // mains-only directory a sample still too thin to show.
        var sw = Stopwatch.StartNew();
        var grouped = await db.ChampionAggregateScopes
            .AsNoTracking()
            .Where(scope => scope.QueueId == (int)options.Value.QueueId)
            .Where(scope => patches.Contains(scope.GameVersion))
            .Where(scope => scope.IsMain)
            .GroupBy(scope => new { scope.GameVersion, scope.ChampionId, scope.Position })
            // Anonymous projection mapped after materialisation: a grouped projection into a struct
            // constructor is one the provider may refuse, at runtime, on the homepage.
            .Select(group => new
            {
                group.Key.GameVersion,
                group.Key.ChampionId,
                group.Key.Position,
                Games = group.Sum(scope => scope.Games)
            })
            .ToListAsync(ct);
        sw.Stop();
        logger.LogInformation(
            "{Surface} sql=lines_past_floor patches={Patches} rows={Rows} elapsed={ElapsedMs}ms",
            Surface, patches.Count, grouped.Count, sw.ElapsedMilliseconds);

        var rows = grouped
            .Select(row => new ChampionDirectoryLine(row.GameVersion, row.ChampionId, row.Position, row.Games))
            .ToList();

        var floor = championsOptions.Value.MinSampleGames;

        // Only rows carrying a lane count. A patch with no line past the floor is absent, read as zero.
        IReadOnlyDictionary<string, int> linesByPatch = ChampionDirectoryLines.Fold(rows)
            .Where(line => ChampionDirectoryLines.ClearsFloor(line, floor))
            .GroupBy(line => line.Patch, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        return linesByPatch;
    }
}
