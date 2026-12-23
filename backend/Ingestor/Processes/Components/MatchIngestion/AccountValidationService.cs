using Data.Entities;
using Ingestor.Persistence;

namespace Ingestor.Processes.Components.MatchIngestion;

public sealed class AccountValidationService(
    IDataSessionFactory sessionFactory,
    TimeProvider timeProvider,
    ILogger<AccountValidationService> logger) : IAccountValidationService
{
    public async Task<bool> ValidateAsync(AccountKey account, CancellationToken ct)
    {
        await using var session = await sessionFactory.CreateAsync(ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // The three statements below are one work unit: a failure between the first and the last would leave the
        // candidates Validated while the account stayed Processing until its claim lease expired. They are
        // set-based ExecuteUpdate calls that never enter the change tracker, so SaveChangesAsync would commit
        // nothing; an explicit transaction is what makes them atomic.
        int updated;
        await using (var transaction = await session.BeginTransactionAsync(ct))
        {
            updated = await session.MainCandidates
                .MarkValidatedForAccountAsync(account.PlatformId, account.Puuid, nowUtc, ct);

            await session.RiotAccounts.UpdateLastMatchIngestAtAsync(account.PlatformId, account.Puuid, nowUtc, ct);
            await session.RiotAccounts.SetMatchIngestStatusAsync(account.PlatformId, account.Puuid, MatchIngestStatus.Idle, ct);
            await transaction.CommitAsync(ct);
        }

        if (updated > 0)
        {
            // Named ops event: an account's candidates surviving ingestion
            // as Validated is the milestone the operator watches for. Logged at
            // Information — the Mongo sink persists registered OpsEvents despite
            // its Warning floor, and /ops/logs can filter on the event name. Emitted
            // after the commit so it only ever reports a promotion that stuck.
            logger.CandidateValidated(updated, account.PlatformId, account.Puuid);
        }

        return updated > 0;
    }

    public async Task ReleaseUningestableAsync(AccountKey account, CancellationToken ct)
    {
        await using var session = await sessionFactory.CreateAsync(ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // Same work unit as ValidateAsync and RevertAsync, for the same reason. Here a partial failure is worse
        // still: the row would keep its place at the head of the claim ordering and be re-claimed immediately,
        // only to prove uningestable again.
        int updated;
        await using (var transaction = await session.BeginTransactionAsync(ct))
        {
            // The candidates themselves are not settled by this — the account was never
            // addressed — so they go back to Queued exactly as a revert would leave them.
            updated = await session.MainCandidates
                .SetStatusForAccountAsync(
                    account.PlatformId,
                    account.Puuid,
                    MainCandidateStatus.Processing,
                    MainCandidateStatus.Queued,
                    ct);

            // The one thing RevertAsync must not do and this must: move the row off the head
            // of the claim ordering, since nothing about its condition will change.
            await session.RiotAccounts.UpdateLastMatchIngestAtAsync(account.PlatformId, account.Puuid, nowUtc, ct);
            await session.RiotAccounts.SetMatchIngestStatusAsync(account.PlatformId, account.Puuid, MatchIngestStatus.Idle, ct);
            await transaction.CommitAsync(ct);
        }

        if (updated > 0)
        {
            // After the commit, like ValidateAsync's: a release that rolled back is not
            // something to report as done.
            logger.UningestableReleased(updated, account.PlatformId, account.Puuid);
        }
    }

    public async Task RevertAsync(AccountKey account, CancellationToken ct)
    {
        await using var session = await sessionFactory.CreateAsync(ct);

        // Same work unit as ValidateAsync, mirrored: releasing the candidates without
        // releasing the account is the failure mode that pins a claim for a whole lease.
        int updated;
        await using (var transaction = await session.BeginTransactionAsync(ct))
        {
            updated = await session.MainCandidates
                .SetStatusForAccountAsync(
                    account.PlatformId,
                    account.Puuid,
                    MainCandidateStatus.Processing,
                    MainCandidateStatus.Queued,
                    ct);

            await session.RiotAccounts.SetMatchIngestStatusAsync(account.PlatformId, account.Puuid, MatchIngestStatus.Idle, ct);
            await transaction.CommitAsync(ct);
        }

        if (updated > 0)
        {
            logger.ClaimReverted(updated, account.PlatformId, account.Puuid);
        }
    }
}
