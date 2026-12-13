using Data.Entities;

namespace Ingestor.Persistence;

public interface IMainCandidateRepository
{
    Task<int> SetStatusForAccountAsync(string platformId, string puuid, MainCandidateStatus from, MainCandidateStatus to, CancellationToken ct);
    Task<int> SetStatusForAccountAsync(string platformId, string puuid, IReadOnlyCollection<MainCandidateStatus> from, MainCandidateStatus to, CancellationToken ct);

    /// <summary>
    /// Set-based transition for many accounts at once: one query per distinct platform rather than per
    /// account. Returns the accounts that had at least one <paramref name="from"/> row transitioned, not
    /// a row count, since one account can carry several candidate rows (one per champion).
    /// </summary>
    Task<IReadOnlyCollection<AccountKey>> SetStatusForAccountsAsync(
        IReadOnlyCollection<AccountKey> accounts,
        MainCandidateStatus from,
        MainCandidateStatus to,
        CancellationToken ct);
    /// <summary>
    /// The <see cref="MainCandidateStatus.Processing"/> → <see cref="MainCandidateStatus.Validated"/>
    /// promotion, stamping <see cref="MainCandidate.ValidatedAtUtc"/> in the same statement. A separate
    /// method because this is the only transition that owns that column; every other one leaves it alone.
    /// </summary>
    /// <remarks>
    /// A re-validated candidate is re-stamped: the column is when it last cleared ingestion, which the
    /// queue-latency snapshot measures against <see cref="MainCandidate.ScoredAtUtc"/> (itself reset on
    /// rescoring). It stays non-null either way, so the never-promoted pruning predicate is unaffected.
    /// </remarks>
    Task<int> MarkValidatedForAccountAsync(string platformId, string puuid, DateTime validatedAtUtc, CancellationToken ct);

    Task<List<MainCandidate>> GetNewBatchAsync(int batchSize, CancellationToken ct);
    Task<List<MainCandidate>> GetByPlatformPuuidAndChampionsAsync(string platformId, string puuid, List<int> championIds, CancellationToken ct);

    /// <summary>
    /// Tracked candidates for any of the given platforms and puuids, so the harvest can
    /// load every existing candidate it might refresh in one query instead of one per row.
    /// </summary>
    Task<List<MainCandidate>> GetByPlatformsAndPuuidsAsync(
        IReadOnlyCollection<string> platformIds,
        IReadOnlyCollection<string> puuids,
        CancellationToken ct);

    /// <summary>
    /// The platform's best-scored candidates awaiting promotion, highest score first.
    /// <c>deprioritizedChampionIds</c> (champions at or above the coverage target) sort to the back
    /// whatever their score: a priority, not a filter, so they are still promoted when the rest of the
    /// pool does not fill <c>take</c>. Candidates of an already-ingested account are filtered out:
    /// breadth only claims never-ingested accounts, so promoting them would only park them in the queue.
    /// </summary>
    Task<List<MainCandidate>> GetScoredByPlatformAsync(
        string platformId,
        int take,
        IReadOnlyCollection<int> deprioritizedChampionIds,
        CancellationToken ct);

    /// <summary>
    /// Deletes never-promoted candidates that have gone stale: still <see cref="MainCandidateStatus.New"/>
    /// or <see cref="MainCandidateStatus.Scored"/>, never validated, and last active before
    /// <paramref name="lastPlayCutoffUtc"/>. Returns the number of rows removed. Queued/Processing and
    /// Validated candidates are never touched. Bounds <c>main_candidates</c> growth from the harvest.
    /// </summary>
    Task<int> PruneStaleNeverPromotedAsync(DateTime lastPlayCutoffUtc, CancellationToken ct);

    /// <summary>How many candidates sit in <c>Queued</c> per platform: the queue depth the intake cap is measured against.</summary>
    Task<IReadOnlyDictionary<string, int>> GetQueuedDepthByPlatformAsync(CancellationToken ct);

    /// <summary>
    /// Demotes up to <paramref name="batchSize"/> of the lowest-scored <c>Queued</c> candidates on
    /// <paramref name="platformId"/> back to <c>Scored</c> and returns how many moved. Never deletes: a
    /// demoted candidate is re-ranked. The batch size is explicit so draining a very deep queue makes
    /// bounded, committed progress instead of blowing the command timeout in one statement.
    /// </summary>
    Task<int> DemoteLowestScoredQueuedAsync(string platformId, int batchSize, CancellationToken ct);

    /// <summary>
    /// Moves up to <paramref name="batchSize"/> <c>Queued</c> candidates on <paramref name="platformId"/>
    /// whose account has already been ingested back to <c>Scored</c>, and returns how many moved. The
    /// breadth arm no longer takes those accounts and the ranking no longer offers them, so the rows
    /// would otherwise hold a queue place for good. Never deletes.
    /// </summary>
    Task<int> SettleQueuedForIngestedAccountsAsync(string platformId, int batchSize, CancellationToken ct);

    /// <summary>
    /// Returns every <see cref="MainCandidateStatus.Processing"/> row that no live claim
    /// stands behind — the account's lease was taken before <paramref name="leaseCutoffUtc"/>,
    /// or the account is Idle, or it no longer exists — to <see cref="MainCandidateStatus.Queued"/>.
    /// Set-based; returns the number of rows released.
    /// </summary>
    /// <remarks>
    /// Processing is a lease state, and every ordinary exit path settles it (<c>ValidateAsync</c>,
    /// <c>RevertAsync</c>, <c>ReleaseUningestableAsync</c>). A hard stop (an OOM kill, a restart, a
    /// revert that itself failed) has no exit path, and the claim cannot recover the rows: it selects
    /// accounts holding an active main or a <see cref="MainCandidateStatus.Queued"/> candidate, and an
    /// account whose candidates are all stuck at Processing matches neither. Hence a sweep of its own.
    ///
    /// Expressed as "no live claim" rather than "an expired claim" so a candidate whose account row was
    /// deleted is released too.
    /// </remarks>
    Task<int> ReleaseExpiredClaimsAsync(DateTime leaseCutoffUtc, CancellationToken ct);

    /// <summary>
    /// <see cref="ReleaseExpiredClaimsAsync(DateTime, CancellationToken)"/> narrowed to the candidates of
    /// <paramref name="platforms"/>, or every candidate when null.
    /// </summary>
    Task<int> ReleaseExpiredClaimsAsync(
        DateTime leaseCutoffUtc,
        IReadOnlyCollection<string>? platforms,
        CancellationToken ct);

    /// <summary>
    /// Of <paramref name="puuids"/> on <paramref name="platformId"/>, the ones that already carry a
    /// candidate row seen at or after <paramref name="seenSinceUtc"/>: the accounts whose
    /// champion-mastery call would re-read masteries we just stored.
    /// </summary>
    Task<HashSet<string>> GetPuuidsWithCandidatesSeenSinceAsync(
        string platformId,
        IReadOnlyCollection<string> puuids,
        DateTime seenSinceUtc,
        CancellationToken ct);

    void Add(MainCandidate candidate);
}
