using System.Net;
using Core;
using Core.Lol.Identifiers;
using Data.Entities;
using Data.Logging;
using Data.Logging.Mongo;
using Data.Ops.Mongo;
using Data.Pipeline;
using Ingestor.Persistence;
using Ingestor.Options;
using Ingestor.Processes.Components.Discovery;
using Ingestor.Processes.Summaries;
using Ingestor.Riot;
using Ingestor.Riot.Dto;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

/// <summary>
/// Drains the "seed by Riot ID" intake: claims Pending <see cref="SeedRequestDocument"/>s, resolves
/// each Riot ID to a PUUID via account-v1, upserts the <see cref="RiotAccount"/> and its
/// mastery-derived <see cref="MainCandidate"/>s (reusing the Discovery components), then promotes
/// those candidates straight to <see cref="MainCandidateStatus.Queued"/>, skipping the competitive
/// top-N <c>ScoringProcess</c> so an explicitly-seeded account is always ingested. The queue lives in
/// Mongo; the account/candidate writes stay in SQL.
/// </summary>
[PipelineStep(JobMode.ManualSeedOnly)]
public sealed class ManualSeedProcess(
    ILogger<ManualSeedProcess> logger,
    IRiotAccountClient riotAccountClient,
    IRiotPlatformClient riotPlatformClient,
    IDataSessionFactory sessionFactory,
    ISeedRequestStore seedRequestStore,
    IAccountUpsertService accountUpsertService,
    ICandidateUpsertService candidateUpsertService,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    IOptions<ManualSeedOptions> manualSeedOptions) : IIngestorProcess
{

    // New = freshly upserted; Scored = discovered but not in the competitive top-N.
    // Queued/Processing/Validated are already in or through the pipeline.
    private static readonly MainCandidateStatus[] RequeueableStatuses =
        [MainCandidateStatus.New, MainCandidateStatus.Scored];
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var options = manualSeedOptions.Value;
        var batchSize = Math.Max(1, options.BatchSize);

        var pending = await seedRequestStore.GetPendingAsync(batchSize, ct);
        if (pending.Count == 0)
        {
            return new ManualSeedNoWorkSummary("No pending seed requests.", 0);
        }

        var summary = new SeedSummary();
        foreach (var id in pending.Select(request => request.Id))
        {
            ct.ThrowIfCancellationRequested();
            await ProcessRequestAsync(id, options, summary, ct);
        }

        return new ManualSeedSummary(
            summary.Claimed,
            summary.Ingested,
            summary.NotFound,
            summary.Failed,
            summary.CandidatesQueued,
            summary.NoSummonerOnPlatform);
    }

    private async Task ProcessRequestAsync(Guid id, ManualSeedOptions options, SeedSummary summary, CancellationToken ct)
    {
        // Atomic claim: Pending -> Resolving in one guarded update, so two concurrent runs cannot pick the
        // same request. False means another run claimed it, or the document changed or vanished.
        var claimed = await seedRequestStore.ClaimAsync(id, ct);
        if (!claimed)
        {
            return;
        }

        summary.Claimed++;

        var request = await seedRequestStore.GetByIdAsync(id, ct);
        if (request is null)
        {
            return;
        }

        var attempt = new SeedAttempt();
        try
        {
            await ResolveAndIngestAsync(request, options, summary, attempt, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Interrupted after the claim: reset to Pending so a later run can re-claim it. GetPendingAsync
            // only loads Pending documents and SeedRequestService treats a lingering Resolving one as the
            // idempotent result, so leaving it Resolving would strand it. ct is already cancelled.
            await seedRequestStore.ResetResolvingToPendingAsync(request.Id, CancellationToken.None);
            throw;
        }
        catch (Exception ex) when (attempt.SqlCommitted)
        {
            // The account and its candidates are written and queued; only the terminal write failed. Marking
            // the request Failed would report a seed that happened as one that did not, so give the claim
            // back: the next run redoes the idempotent upsert and stamps Ingested. If the store is unreachable
            // this throws too and the request stays Resolving until the next boot returns it.
            logger.LogWarning(
                ex,
                "Seed request {SeedRequestId} was ingested but its terminal state could not be written; returned to Pending for a retry.",
                request.Id);
            await seedRequestStore.ResetResolvingToPendingAsync(request.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Any Riot/DB failure terminates this request as Failed with a truncated error, leaving the rest of
            // the batch unaffected.
            logger.LogWarning(OpsEvents.SeedRequestFailed, ex, "Seed request {SeedRequestId} failed.", request.Id);
            summary.Failed++;
            await seedRequestStore.MarkFailedAsync(
                request.Id, StoredText.Truncate(ex.Message, StoredText.MaxErrorLength), timeProvider.GetUtcNow().UtcDateTime, ct);
        }
    }

    private async Task ResolveAndIngestAsync(
        SeedRequestDocument request,
        ManualSeedOptions options,
        SeedSummary summary,
        SeedAttempt attempt,
        CancellationToken ct)
    {
        var platform = PlatformId.Parse(request.PlatformId).Route;
        var regional = platform.ToRegional();

        var account = await riotAccountClient.GetByRiotIdAsync(request.GameName, request.TagLine, regional, ct);
        if (account is null || string.IsNullOrWhiteSpace(account.Puuid))
        {
            await seedRequestStore.MarkFailedAsync(request.Id, "Riot ID not found", timeProvider.GetUtcNow().UtcDateTime, ct);
            summary.NotFound++;

            // An unresolvable Riot ID (typo, renamed account) is the other terminal failure of a seed request.
            logger.LogWarning(
                OpsEvents.SeedRequestFailed,
                "Seed request {SeedRequestId} failed: Riot ID {GameName}#{TagLine} not found.",
                request.Id,
                request.GameName,
                request.TagLine);
            return;
        }

        // summoner-v4 gives the profile fields AccountUpsertService writes (summonerId, icon, level);
        // account-v1 above gives the authoritative Riot ID, which Discovery's upsert leaves blank, so
        // GameName/TagLine are backfilled here.
        RiotSummonerDto summoner;
        try
        {
            summoner = await riotPlatformClient.GetSummonerByPuuidAsync(platform, account.Puuid, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // The Riot ID exists on the regional cluster but has never played on the submitted platform (a
            // wrong platform, typical of scraped batches). An expected terminal outcome: a readable error for
            // the operator, no stack trace, its own counter.
            await seedRequestStore.MarkFailedAsync(
                request.Id,
                $"Account exists on {regional} but has no summoner on {request.PlatformId}",
                timeProvider.GetUtcNow().UtcDateTime,
                ct);
            summary.NoSummonerOnPlatform++;
            logger.LogWarning(
                OpsEvents.SeedRequestFailed,
                "Seed request {SeedRequestId} failed: {GameName}#{TagLine} exists on {Regional} but has no summoner on {Platform}.",
                request.Id,
                request.GameName,
                request.TagLine,
                regional,
                request.PlatformId);
            return;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // A session per request: the account/candidate writes stay in SQL, and a
        // DB failure on one request must not poison the change tracker for the
        // rest of the batch.
        await using var session = await sessionFactory.CreateAsync(ct);

        var upsert = await accountUpsertService.UpsertAsync(session, platform, summoner, nowUtc, ct);
        upsert.Account.GameName = account.GameName ?? string.Empty;
        upsert.Account.TagLine = account.TagLine;

        // Build the mastery-derived candidates like Discovery. CandidateUpsertService reads only
        // TopChampionsPerAccount and MaxLastPlayDays off DiscoveryOptions, so a thin adapter suffices.
        var masteries = await riotPlatformClient.GetChampionMasteriesAsync(platform, account.Puuid, ct);
        await candidateUpsertService.UpsertAsync(
            session,
            request.PlatformId,
            account.Puuid,
            masteries,
            new DiscoveryOptions
            {
                TopChampionsPerAccount = options.TopChampionsPerAccount,
                MaxLastPlayDays = options.MaxLastPlayDays
            },
            nowUtc,
            ct);

        // Persist before promoting: SetStatusForAccountAsync is a set-based ExecuteUpdate, so the rows must
        // exist first.
        await session.SaveChangesAsync(ct);

        // Requeue from both New and Scored: re-seeding an account whose candidates already lost
        // competitive scoring must still ingest it, since MatchIngestionProcess only picks Queued
        // candidates and the request would otherwise report success without ingesting.
        var queued = await session.MainCandidates.SetStatusForAccountAsync(
            request.PlatformId,
            account.Puuid,
            RequeueableStatuses,
            MainCandidateStatus.Queued,
            ct);
        summary.CandidatesQueued += queued;
        attempt.SqlCommitted = true;

        var marked = await seedRequestStore.MarkIngestedAsync(
            request.Id, account.Puuid, upsert.Account.Id, timeProvider.GetUtcNow().UtcDateTime, ct);
        if (!marked)
        {
            // Guarded on Resolving: the claim is no longer ours (another boot gave it back, or something closed
            // it), so whatever state it holds now stands.
            logger.LogWarning(
                "Seed request {SeedRequestId} was no longer Resolving when its ingest completed; its state was left as it is.",
                request.Id);
            return;
        }

        summary.Ingested++;

        // Information-level ops event, persisted by the Mongo sink and filterable on /ops/logs; the
        // audit_events record below is the operator-action trail.
        logger.LogInformation(
            OpsEvents.SeedRequestResolved,
            "Seed request {SeedRequestId} resolved: {GameName}#{TagLine} on {Platform} ingested, {CandidatesQueued} candidate(s) queued.",
            request.Id,
            request.GameName,
            request.TagLine,
            request.PlatformId,
            queued);

        // Operator-action audit of the terminal outcome, with the resolved identity. Best-effort and
        // isolated from the failure path: the request is already marked Ingested, and an escaping throw
        // would make ProcessRequestAsync's catch flip a successful account to Failed. TryRecordAsync only
        // logs a Warning, so under a Mongo outage the seed still succeeds and only the audit event is missed.
        await auditLog.TryRecordAsync(
            new AuditEntry(
                AuditActions.SeedAccountIngested,
                AuditActors.Ingestor,
                AuditTargets.SeedRequest,
                request.Id.ToString(),
                new Dictionary<string, string>
                {
                    ["gameName"] = request.GameName,
                    ["tagLine"] = request.TagLine,
                    ["platformId"] = request.PlatformId,
                    ["resolvedPuuid"] = account.Puuid,
                    ["candidatesQueued"] = queued.ToString()
                }),
            logger,
            ct);
    }

    /// <summary>How far one request got: past this point a failure is not the seed's.</summary>
    private sealed class SeedAttempt
    {
        public bool SqlCommitted { get; set; }
    }

    private sealed class SeedSummary
    {
        public int Claimed { get; set; }
        public int Ingested { get; set; }
        public int NotFound { get; set; }
        public int NoSummonerOnPlatform { get; set; }
        public int Failed { get; set; }
        public int CandidatesQueued { get; set; }
    }
}
