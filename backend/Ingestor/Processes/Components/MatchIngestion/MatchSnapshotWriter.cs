using System.Collections.Concurrent;
using Core.Lol.Identifiers;
using Core.Options;
using Data.Entities;
using Ingestor.Persistence;
using Ingestor.Options;
using Ingestor.Riot;
using Ingestor.Riot.Dto;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes.Components.MatchIngestion;

public sealed class MatchSnapshotWriter(
    IRiotMatchClient riotMatchClient,
    TimeProvider timeProvider,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IOptions<MainActivityOptions> mainActivityOptions) : IMatchSnapshotWriter
{
    /// <summary>
    /// How far before the previous ingest the <c>startTime</c> window opens. One hour covers a
    /// long game that started before the last claim and ended after it, plus clock skew.
    /// </summary>
    private static readonly TimeSpan StartTimeSafetyMargin = TimeSpan.FromHours(1);

    private readonly int _targetQueueId = (int)mainAnalysisOptions.Value.QueueId;

    /// <summary>Riot's maximum for the match-ids endpoint's <c>count</c>.</summary>
    private const int RiotMatchIdsMaxCount = 100;

    /// <summary>
    /// Extra ids requested on top of the games the ladder says are owed, covering a game the ladder has
    /// counted before match-v5 published it and any drift between the two.
    /// </summary>
    private const int OwedGamesMargin = 5;

    public async Task<SnapshotIngestionPlan> PrepareAsync(
        IDataSession session,
        string platformId,
        string puuid,
        RegionalRoute region,
        int matchesPerAccount,
        int maxFetchConcurrency,
        CancellationToken ct)
    {
        // Read the account first: its last ingest time bounds the id listing below, so a claim that comes
        // round again an hour later re-lists an hour of history instead of a fixed window of stored ids.
        var trackedAccount = await session.RiotAccounts.GetByKeyAsync(platformId, puuid, ct);

        var allMatchIds = (await riotMatchClient.GetMatchIdsAsync(
                BuildMatchIdQuery(puuid, region, matchesPerAccount, trackedAccount),
                ct))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var scan = await ExistingMatchScanner.ScanAsync(session, allMatchIds, ct);

        // Downstream order is irrelevant (catalog keys are deduplicated, each match persists independently),
        // so a ConcurrentBag avoids a pre-sized slot array whose unset entries would surface as a
        // NullReferenceException if a caller ever swallowed a fetch exception. The per-routing-value rate
        // limiter bounds the request rate; MaxDegreeOfParallelism only caps how many are in flight.
        var fetched = new ConcurrentBag<FetchedMatch>();
        await Parallel.ForEachAsync(
            scan.Fresh,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, maxFetchConcurrency),
                CancellationToken = ct
            },
            async (matchId, token) =>
            {
                fetched.Add(new FetchedMatch(matchId, await riotMatchClient.GetMatchAsync(matchId, region, token)));
            });

        // Only the tracked queue is stored. Riot's type=ranked id fetch still returns other ranked queues
        // (notably flex); drop them before building perk-catalog keys or persisting, so a discarded match
        // neither upserts catalog rows nor enters the new-match set the timeline pass consumes.
        //
        // Ordered by id so the write phase is deterministic: the bag's enumeration order is not, and a
        // stable order keeps batch boundaries (and their savepoints) reproducible across a retry.
        //
        // A shell (endOfGameResult other than GameComplete) is dropped here too: it is not a game, and
        // stored it would count as one in every fold and on every profile.
        var onQueue = fetched
            .Where(item => item.Dto.Info.QueueId == _targetQueueId)
            .ToList();
        var targetMatches = onQueue
            .Where(item => RiotMatchMapper.IsCompletedGame(item.Dto))
            .OrderBy(item => item.MatchId, StringComparer.Ordinal)
            .ToList();

        // One lookup for every account referenced by the batch instead of one per match,
        // and it lands here rather than under the write transaction — the mapper only
        // reads the row ids to link participants.
        var participantAccounts = await session.RiotAccounts.GetByKeysAsync(
            targetMatches
                .SelectMany(item => item.Dto.Info.Participants)
                .Select(participant => new AccountKey(platformId, participant.Puuid))
                .Distinct()
                .ToArray(),
            ct);

        return new SnapshotIngestionPlan(
            allMatchIds,
            scan.Existing,
            targetMatches,
            participantAccounts,
            trackedAccount?.Id,
            fetched.Count - onQueue.Count,
            onQueue.Count - targetMatches.Count);
    }

    /// <summary>
    /// Narrows the id listing to what this pipeline can actually store.
    /// <para>
    /// The queue comes from the configured tracked queue rather than a literal 420, so it cannot drift
    /// from the post-fetch filter in <see cref="PrepareAsync"/>, which stays as a safety net.
    /// </para>
    /// <para>
    /// <c>startTime</c> is the account's last ingest minus one hour: a match that ended after the previous
    /// claim may have started before it, and the hour bounds a League game plus clock skew. Unset on a
    /// first ingestion, so the full <c>MatchesPerAccount</c> window is listed once.
    /// </para>
    /// <para>
    /// The count is widened to the games the ladder says the player owes: a fixed window silently
    /// truncates whoever plays most, exactly the players the site is about. Widening is free (the ids
    /// endpoint is one call whatever the count, capped by Riot at 100). <c>MatchesPerAccount</c> stays
    /// the floor.
    /// </para>
    /// </summary>
    private MatchIdQuery BuildMatchIdQuery(
        string puuid,
        RegionalRoute region,
        int matchesPerAccount,
        RiotAccount? trackedAccount)
    {
        var owed = LadderGamesOwed.From(trackedAccount?.LadderGames, trackedAccount?.LadderGamesAtLastIngest);

        // The margin covers what the two counters cannot agree on: a game the ladder has
        // already counted but match-v5 has not yet published, and the queues the ladder count
        // does not distinguish.
        var count = owed > 0
            ? Math.Clamp(owed + OwedGamesMargin, matchesPerAccount, RiotMatchIdsMaxCount)
            : matchesPerAccount;

        return new MatchIdQuery(
            puuid,
            region,
            count,
            _targetQueueId,
            trackedAccount?.LastMatchIngestAtUtc?.Add(-StartTimeSafetyMargin));
    }

    public async Task<SnapshotIngestionResult> WriteAsync(
        IDataSession session,
        SnapshotIngestionPlan plan,
        string platformId,
        string puuid,
        int saveBatchSize,
        CancellationToken ct)
    {
        if (plan.TrackedAccountId is { } trackedAccountId)
        {
            await MatchAccountBackfiller.BackfillAsync(session, plan.ExistingMatchIds, puuid, trackedAccountId, ct);
        }

        var batchSize = Math.Max(1, saveBatchSize);
        var inserted = 0;
        var persistedIds = new List<string>(plan.TargetMatches.Count);

        foreach (var batch in plan.TargetMatches.Chunk(batchSize))
        {

            // Pre-resolve perk catalog ids for the whole batch before adding any match/participant entities to
            // the change tracker. The catalog upsert runs its own SaveChanges; if match entities were already
            // Added, a catalog uniqueness clash would roll back the match transaction, the ChangeTracker.Clear()
            // would drop those entities, and the batch's final SaveChanges could commit orphan perk_selections.
            var catalogKeys = batch
                .SelectMany(item => RiotMatchMapper.BuildPerkSelectionRows(item.Dto, item.MatchId))
                .Select(selection => selection.Key)
                .ToArray();
            var catalogIds = await session.MatchParticipants.GetOrCreatePerkCatalogIdsAsync(catalogKeys, ct);

            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            foreach (var (matchId, dto) in batch)
            {
                PersistMatch(session, dto, platformId, plan.ParticipantAccounts, catalogIds, nowUtc);
                persistedIds.Add(matchId);
                inserted++;
            }

            await session.SaveChangesAsync(ct);
        }

        var activity = await RecordMainActivityAsync(session, plan, platformId, ct);
        await session.RiotAccounts.RecordMatchSummonerProfilesAsync(
            platformId,
            BuildSummonerObservations(plan),
            ct);

        return new SnapshotIngestionResult(
            plan.AllMatchIds,
            persistedIds,
            inserted,
            plan.ExistingMatchIds.Count,
            plan.SkippedWrongQueue,
            activity.MainsReactivated,
            plan.SkippedShell);
    }

    /// <summary>
    /// Match participation is the primary activity signal for mains: every fresh match names ten
    /// accounts and the champion each played, at no Riot cost. Recorded inside the caller's transaction,
    /// so it commits or rolls back with the matches it was read from. Only fresh matches count: an id
    /// already stored was observed when it was first written.
    /// </summary>
    private async Task<MatchActivityRecordResult> RecordMainActivityAsync(
        IDataSession session,
        SnapshotIngestionPlan plan,
        string platformId,
        CancellationToken ct)
    {
        var observations = new List<MatchActivityObservation>(plan.TargetMatches.Count * 10);
        foreach (var (_, dto) in plan.TargetMatches)
        {
            if (RiotValueConverters.ToUtcDateTime(dto.Info.GameStartTimestamp) is not { } playedAtUtc)
            {
                continue;
            }

            observations.AddRange(dto.Info.Participants
                .Where(participant => !string.IsNullOrWhiteSpace(participant.Puuid))
                .Select(participant => new MatchActivityObservation(participant.Puuid, participant.ChampionId, playedAtUtc)));
        }

        // The same window the mastery check deactivates by, so a game that would keep a main
        // active there is the one that brings it back here.
        var activeSinceUtc = timeProvider.GetUtcNow().UtcDateTime
            .AddDays(-Math.Max(0, mainActivityOptions.Value.InactiveAfterDays));

        return await session.MainChampionStats.RecordMatchActivityAsync(platformId, observations, activeSinceUtc, ct);
    }

    /// <summary>
    /// Every match-v5 participant carries its profile icon and summoner level, so the accounts a fresh
    /// match names get them at no Riot cost. Otherwise a harvested account never has an icon: account-v1
    /// does not return one, and summoner-v4 is only called by ladder discovery and the manual seed.
    /// </summary>
    private static List<MatchSummonerObservation> BuildSummonerObservations(SnapshotIngestionPlan plan)
    {
        var observations = new List<MatchSummonerObservation>(plan.TargetMatches.Count * 10);
        foreach (var (_, dto) in plan.TargetMatches)
        {
            if (RiotValueConverters.ToUtcDateTime(dto.Info.GameStartTimestamp) is not { } playedAtUtc)
            {
                continue;
            }

            observations.AddRange(dto.Info.Participants.Select(participant => new MatchSummonerObservation(
                participant.Puuid,
                participant.ProfileIcon,
                participant.SummonerLevel,
                playedAtUtc)));
        }

        return observations;
    }

    private static void PersistMatch(
        IDataSession session,
        RiotMatchDto matchDto,
        string platformId,
        IReadOnlyDictionary<AccountKey, RiotAccount> participantAccounts,
        IReadOnlyDictionary<PerkCatalogKey, int> catalogIds,
        DateTime nowUtc)
    {
        var mapped = RiotMatchMapper.Map(matchDto, platformId, participantAccounts, nowUtc);

        session.Matches.Add(mapped.Match);
        session.MatchParticipants.AddRange(mapped.Participants);
        session.MatchBans.AddRange(mapped.Bans);

        var perkSelections = mapped.PerkSelections.Select(selection => new ParticipantPerkSelection
        {
            MatchId = selection.MatchId,
            ParticipantId = selection.ParticipantId,
            PerkSelectionCatalogId = catalogIds[selection.Key]
        });

        session.MatchParticipants.AddPerkSelections(perkSelections);
    }
}
