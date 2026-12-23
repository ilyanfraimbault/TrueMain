using System.Linq.Expressions;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes.Components.IncrementalFolds;

/// <summary>
/// The drain loop shared by the incremental per-match folds. Each of them folds every
/// pending match of the analysed queue exactly once: select the next batch of match ids whose
/// flag is still false, fold it on a fresh <see cref="TrueMainDbContext"/>, and stop when the
/// backlog is drained, a batch comes back short, or <c>maxPerRun</c> matches have been folded.
/// What a fold reads and accumulates stays in the fold; it ends its batch with
/// <c>CommitBatchAsync</c> — its upserts and its flags, in one transaction.
/// </summary>
internal static class IncrementalMatchFold
{
    /// <summary>
    /// Drains <paramref name="pending"/> matches of <paramref name="queueId"/>, oldest id first,
    /// in batches of <paramref name="batchSize"/>, handing each batch to <paramref name="foldBatch"/>
    /// on its own context. <paramref name="foldBatch"/> must flip the fold's flag for every id it
    /// is given, otherwise the next iteration selects the same batch again.
    /// </summary>
    public static Task<IncrementalFoldProgress> RunAsync(
        IDbContextFactory<TrueMainDbContext> dbContextFactory,
        int queueId,
        Expression<Func<Match, bool>> pending,
        int batchSize,
        int maxPerRun,
        Func<TrueMainDbContext, List<string>, CancellationToken, Task> foldBatch,
        CancellationToken ct)
        => RunAsync(
            dbContextFactory,
            queueId,
            pending,
            matches => matches.OrderBy(m => m.Id),
            batchSize,
            maxPerRun,
            foldBatch,
            ct);

    /// <summary>
    /// The same, with the batches taken in <paramref name="order"/>: the end state of an additive
    /// fold does not depend on it, but which slices become readable first does.
    /// </summary>
    public static Task<IncrementalFoldProgress> RunAsync(
        IDbContextFactory<TrueMainDbContext> dbContextFactory,
        int queueId,
        Expression<Func<Match, bool>> pending,
        Func<IQueryable<Match>, IOrderedQueryable<Match>> order,
        int batchSize,
        int maxPerRun,
        Func<TrueMainDbContext, List<string>, CancellationToken, Task> foldBatch,
        CancellationToken ct)
        => DrainAsync(
            batchSize,
            maxPerRun,
            async (take, token) =>
            {
                await using var db = await dbContextFactory.CreateDbContextAsync(token);

                // Each fold keeps a partial index on its pending flag, so this stays an
                // index scan over the tail ingested since the previous run.
                var matchIds = await order(db.Matches
                        .AsNoTracking()
                        .Where(m => m.QueueId == queueId)
                        .Where(pending))
                    .Take(take)
                    .Select(m => m.Id)
                    .ToListAsync(token);

                if (matchIds.Count == 0)
                {
                    return 0;
                }

                await foldBatch(db, matchIds, token);
                return matchIds.Count;
            },
            ct);

    /// <summary>
    /// The paging arithmetic on its own: asks <paramref name="foldNextBatch"/> for at most
    /// <c>take</c> matches per call and returns how many it folded. A <paramref name="maxPerRun"/>
    /// of 0 means unbounded; otherwise the last batch is shrunk so the run never exceeds it.
    /// </summary>
    public static async Task<IncrementalFoldProgress> DrainAsync(
        int batchSize,
        int maxPerRun,
        Func<int, CancellationToken, Task<int>> foldNextBatch,
        CancellationToken ct)
    {
        var processed = 0;
        var batches = 0;

        while (maxPerRun == 0 || processed < maxPerRun)
        {
            ct.ThrowIfCancellationRequested();

            var take = maxPerRun == 0 ? batchSize : Math.Min(batchSize, maxPerRun - processed);

            var folded = await foldNextBatch(take, ct);
            if (folded == 0)
            {
                break;
            }

            processed += folded;
            batches++;

            if (folded < take)
            {
                break;
            }
        }

        return new IncrementalFoldProgress(processed, batches);
    }

    /// <summary>
    /// Ends a fold's batch: <paramref name="write"/>'s upserts and <paramref name="flag"/> set on
    /// every one of <paramref name="matchIds"/>, in one transaction, so a match is never flagged
    /// with only part of its fold written, nor written twice.
    /// </summary>
    public static Task CommitBatchAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        Expression<Func<Match, bool>> flag,
        Func<CancellationToken, Task> write,
        CancellationToken ct)
        => CommitBatchAsync(db, matchIds, [flag], write, ct);

    /// <summary>
    /// The same for a pass that writes several aggregates: every one of <paramref name="flags"/>
    /// is set in the transaction that writes them.
    /// </summary>
    public static async Task CommitBatchAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        IReadOnlyList<Expression<Func<Match, bool>>> flags,
        Func<CancellationToken, Task> write,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await write(ct);
        await FlagAsync(db, matchIds, flags, ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Sets <paramref name="flag"/> on <paramref name="matchIds"/>, in the caller's transaction if any.</summary>
    public static Task FlagAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        Expression<Func<Match, bool>> flag,
        CancellationToken ct)
        => FlagAsync(db, matchIds, [flag], ct);

    private static Task FlagAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        IReadOnlyList<Expression<Func<Match, bool>>> flags,
        CancellationToken ct)
        => db.Matches
            .Where(m => matchIds.Contains(m.Id))
            .ExecuteUpdateAsync(
                setters =>
                {
                    foreach (var flag in flags)
                    {
                        setters.SetProperty(flag, true);
                    }
                },
                ct);
}

/// <summary>How many matches one run of an incremental fold folded, over how many batches.</summary>
internal readonly record struct IncrementalFoldProgress(int Matches, int Batches);
