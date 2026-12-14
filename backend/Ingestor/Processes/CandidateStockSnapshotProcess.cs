using Data;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;
using Observability.Metrics;

namespace Ingestor.Processes;

/// <summary>
/// Records how many candidates sit in each status, per platform, into <c>candidate_stock_snapshots</c>, so
/// the admin candidates panel can chart the funnel's level over time next to the series that chart its flow.
///
/// <para>
/// <b>A snapshot, not a query over history.</b> The stock cannot be reconstructed from
/// <c>main_candidates</c> afterwards: there is no <c>QueuedAtUtc</c>, so Scored and Queued cannot be told
/// apart in the past, and pruning and demotion delete rows outright, so every past level would be
/// understated. It has to be measured forward-only.
/// </para>
///
/// <para>
/// <b>Cheap enough to run every pass.</b> One grouped scan of <c>main_candidates</c> and one small bulk
/// upsert. Like <see cref="StorageSnapshotProcess"/>, documents are keyed on the period rather than the
/// run, so back-to-back runs refresh the hour's reading and no "already ran this hour" guard is needed.
/// </para>
///
/// <para>
/// Runs after <see cref="MatchDataRetentionProcess"/>, like the storage snapshot: retention prunes stale
/// candidates and demotes the excess of an over-full queue, so a reading taken before it is a peak the
/// pipeline does not sit at.
/// </para>
/// </summary>
[PipelineStep(JobMode.CandidateStockSnapshotOnly)]
public sealed class CandidateStockSnapshotProcess(
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    ICandidateStockSnapshotStore store,
    TimeProvider timeProvider) : IIngestorProcess
{
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        var groups = await db.MainCandidates
            .AsNoTracking()
            .GroupBy(candidate => new { candidate.PlatformId, candidate.Status })
            .Select(group => new
            {
                group.Key.PlatformId,
                group.Key.Status,
                Count = (long)group.LongCount(),
                Accounts = (long)group.Select(candidate => candidate.Puuid).Distinct().LongCount()
            })
            .ToListAsync(ct);

        var samples = BuildSamples(groups.Select(row => (row.PlatformId, row.Status, row.Count, row.Accounts)));

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var written = await store.UpsertHourAsync(nowUtc, samples, ct);

        var total = samples.Sum(sample => sample.Count);

        return new CandidateStockSnapshotSummary(
            samples.Select(sample => sample.PlatformId).Distinct(StringComparer.Ordinal).Count(),
            samples.Count,
            written,
            total);
    }

    /// <summary>
    /// Expands the grouped counts into one sample per (observed platform, every status). A status with no rows
    /// produces no group, and leaving it out would blur "measured, and empty" with "never measured", which
    /// the panel has to tell apart since <c>New</c> and <c>Processing</c> read 0 whenever the pipeline is
    /// healthy. The platform list is the observed one: inventing a row for every configured platform would
    /// assert a measurement of a population that does not exist.
    ///
    /// <para>
    /// Each group carries its rows and the distinct accounts holding them. The grouping is per platform, so
    /// the accounts figure is distinct on <c>(PlatformId, Puuid)</c> and the read side can sum it across
    /// platforms.
    /// </para>
    /// </summary>
    internal static List<CandidateStockSample> BuildSamples(
        IEnumerable<(string PlatformId, MainCandidateStatus Status, long Count, long Accounts)> groups)
    {
        var counts = new Dictionary<(string PlatformId, MainCandidateStatus Status), (long Count, long Accounts)>();
        foreach (var group in groups)
        {
            counts[(group.PlatformId, group.Status)] = (group.Count, group.Accounts);
        }

        var platforms = counts.Keys
            .Select(key => key.PlatformId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(platform => platform, StringComparer.Ordinal);

        var samples = new List<CandidateStockSample>();
        foreach (var platform in platforms)
        {
            foreach (var status in Enum.GetValues<MainCandidateStatus>())
            {
                var (count, accounts) = counts.GetValueOrDefault((platform, status));
                samples.Add(new CandidateStockSample(platform, status.ToString(), count, accounts));
            }
        }

        return samples;
    }
}
