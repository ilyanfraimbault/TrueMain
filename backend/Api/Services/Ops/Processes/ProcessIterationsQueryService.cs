using Data.Entities;
using Data.Ops.Mongo;
using Data.Pipeline;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Processes;

public interface IProcessIterationsQueryService
{
    /// <summary>
    /// Returns a page of pipeline iterations (newest first), each carrying its
    /// ordered process runs. Only iteration-stamped runs are grouped; un-grouped
    /// historical rows are excluded. When <paramref name="finishedOnly"/> is true,
    /// the in-flight iteration (one with a genuinely Running run) is excluded from
    /// both the page and the total, so a "completed history" list paginates
    /// correctly. <paramref name="lane"/> (<c>fetch</c> or <c>aggregate</c>, case-insensitive)
    /// keeps only the passes that ran that lane; anything else applies no lane filter.
    /// </summary>
    Task<ProcessIterationsReadModel> GetAsync(int? page, int? pageSize, bool finishedOnly, string? lane, CancellationToken ct);

    /// <summary>
    /// The newest pass of each pipeline lane, newest first, each listed once: a <c>Full</c> pass
    /// that is the newest of both lanes appears a single time. A lane that never ran adds nothing.
    /// </summary>
    Task<IReadOnlyList<ProcessIterationReadModel>> GetLatestPerLaneAsync(CancellationToken ct);
}

public sealed class ProcessIterationsQueryService(IProcessRunStore store, IProcessRunBaselineService baselines, TimeProvider clock)
    : IProcessIterationsQueryService
{
    private const int DefaultPageSize = 10;
    private const int MinPageSize = 1;
    private const int MaxPageSize = 50;

    // The Job:Mode values a lane's passes are recorded under (#1362); a single-process pass belongs
    // to no lane and only shows unfiltered.
    private static readonly string[] FetchLaneModes = ModeNames(PipelineLane.Fetch);
    private static readonly string[] AggregateLaneModes = ModeNames(PipelineLane.Aggregate);

    public async Task<IReadOnlyList<ProcessIterationReadModel>> GetLatestPerLaneAsync(CancellationToken ct)
    {
        var latest = new List<ProcessIterationReadModel>();
        foreach (var lane in PipelineCatalog.Lanes)
        {
            var page = await GetAsync(page: 1, pageSize: 1, finishedOnly: false, lane.Id, ct);
            latest.AddRange(page.Iterations);
        }

        return
        [
            .. latest
                .DistinctBy(iteration => iteration.IterationId)
                .OrderByDescending(iteration => iteration.StartedAtUtc)
        ];
    }

    public async Task<ProcessIterationsReadModel> GetAsync(
        int? page, int? pageSize, bool finishedOnly, string? lane, CancellationToken ct)
    {
        var effectivePage = Math.Clamp(page ?? 1, 1, int.MaxValue / MaxPageSize);
        var effectivePageSize = Math.Clamp(pageSize ?? DefaultPageSize, MinPageSize, MaxPageSize);

        // Capture "now" once, up front, so the finishedOnly store filter and the
        // in-memory effective-status mapping below judge staleness against the exact
        // same instant — capturing it twice could disagree by the query's duration.
        var now = clock.GetUtcNow().UtcDateTime;
        var freshCutoff = now - ProcessRunStaleness.Threshold;

        // One header per iteration, newest-first by the pass start, paged inside
        // the store before any per-run materialisation so a deep history stays
        // cheap. `finishedOnly` drops the in-flight pass (a Running run with a
        // still-fresh heartbeat — the same staleness rule the read mapping uses)
        // from BOTH the page and the total.
        var headerPage = await store.QueryIterationsAsync(
            effectivePage, effectivePageSize, finishedOnly, JobModesForLane(lane), freshCutoff, ct);

        if (headerPage.Headers.Count == 0)
        {
            return new ProcessIterationsReadModel
            {
                Iterations = [],
                Total = headerPage.Total,
                Page = effectivePage,
                PageSize = effectivePageSize
            };
        }

        // Pull every run for the page's iterations in one query, then group in
        // memory. The page is capped at MaxPageSize iterations, so this is a small,
        // bounded fetch.
        var runDocuments = await store.GetRunsForIterationsAsync(
            headerPage.Headers.Select(header => header.IterationId).ToList(), ct);

        // Baselines attach to the whole page at once, so each (process, mode) is looked up once.
        var runModels = await baselines.AttachAsync(runDocuments, now, ct);
        var runsByIteration = runDocuments
            .Zip(runModels)
            .GroupBy(pair => pair.First.IterationId!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());

        // Age stale-heartbeat Running rows out to Abandoned in memory (the store
        // returns raw statuses), so IsRunning is true only when a run is
        // *genuinely* in flight. Reuses the single `now` captured above so the
        // page and the finishedOnly filter agree.
        var iterations = headerPage.Headers
            .Select(header =>
            {
                var pairs = runsByIteration.TryGetValue(header.IterationId, out var list) ? list : [];
                var runs = pairs.Select(pair => pair.First).ToList();
                return new ProcessIterationReadModel
                {
                    IterationId = header.IterationId,
                    StartedAtUtc = header.StartedAtUtc,
                    LastActivityAtUtc = runs.Count == 0
                        ? header.StartedAtUtc
                        : runs.Max(LastActivityOf),
                    // Every run of a pass carries the same mode, so the first non-null one
                    // answers for the iteration; null only when the whole pass predates
                    // #1362's stamping.
                    JobMode = runs.Select(run => run.JobMode).FirstOrDefault(mode => mode is not null),
                    IsRunning = runs.Any(run =>
                        ProcessRunStaleness.EffectiveStatus(run.Status, run.LastHeartbeatAtUtc, now)
                        == ProcessRunStatus.Running),
                    Runs = pairs.Select(pair => pair.Second).ToList()
                };
            })
            .ToList();

        return new ProcessIterationsReadModel
        {
            Iterations = iterations,
            Total = headerPage.Total,
            Page = effectivePage,
            PageSize = effectivePageSize
        };
    }

    /// <summary>
    /// When a run last showed a sign of life. A Running document's <c>FinishedAtUtc</c> is a
    /// placeholder equal to its start (#2474), so an in-flight run answers with its heartbeat.
    /// </summary>
    private static DateTime LastActivityOf(ProcessRunDocument run)
        => run.Status == ProcessRunStatus.Running
            ? run.LastHeartbeatAtUtc ?? run.StartedAtUtc
            : run.FinishedAtUtc;

    private static string[] ModeNames(PipelineLane lane)
        => PipelineCatalog.ModesRunning(lane).Select(mode => mode.ToString()).ToArray();

    private static string[]? JobModesForLane(string? lane)
        => PipelineCatalog.Lanes.FirstOrDefault(
                candidate => string.Equals(candidate.Id, lane?.Trim(), StringComparison.OrdinalIgnoreCase))?.Lane switch
            {
                PipelineLane.Fetch => FetchLaneModes,
                PipelineLane.Aggregate => AggregateLaneModes,
                _ => null
            };
}
