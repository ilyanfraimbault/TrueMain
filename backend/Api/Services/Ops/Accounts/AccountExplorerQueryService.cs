using Core.Options;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Observability.Ops;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Sql;

namespace TrueMain.Services.Ops.Accounts;

/// <summary>
/// Traces one Riot ID through the pipeline for the admin account explorer: "why does this player
/// not show up on the site?" has its answer in a different table depending on where the account
/// stalled. This resolves the account and assembles the stages; the per-stage reads live in
/// <see cref="AccountExplorerPanelReads"/> and the verdicts in <see cref="AccountExplorerVerdict"/>.
/// </summary>
/// <remarks>
/// Two rules: nothing is inferred from an absent row without saying so, and no verdict is drawn
/// from configuration this assembly cannot see (the claim lease, the inactivity window and the
/// retained patch count live in the Ingestor), so it reports measured ages and bounds and lets the
/// operator judge.
/// </remarks>
public sealed class AccountExplorerQueryService(
    TrueMainDbContext db,
    ISeedRequestStore seedRequestStore,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// How many same-Riot-ID accounts to surface. A Riot ID is unique within a routing region, so
    /// collisions are rare; the cap keeps a pathological row set from ballooning the payload.
    /// </summary>
    private const int AccountCollisionCap = 10;

    /// <summary>
    /// Seed requests scanned when a Riot ID has no account row. The store's search is a
    /// contains-match on name or tag, so the exact pair is filtered in memory afterwards.
    /// </summary>
    private const int SeedRequestScanLimit = 50;

    private const string EffectiveThresholdNote =
        "The effective IsMain threshold for a given champion sits between the floor and the base "
        + "threshold, interpolated by that champion's coverage deficit. The deficit is computed inside "
        + "the Ingestor at analysis time and never persisted, so only the band can be shown here.";

    private readonly AccountExplorerPanelReads panels = new(db);

    /// <summary>
    /// Traces one Riot ID through the pipeline. Never null: a Riot ID never seen is a read model in
    /// the <c>NeverDiscovered</c> state, an answer this page exists to give.
    /// </summary>
    /// <param name="gameName">Riot ID game name, already parsed out of the route segment.</param>
    /// <param name="tagLine">Riot ID tag line, already parsed out of the route segment.</param>
    /// <param name="platformId">
    /// Canonical platform id to restrict the search to, or null for every region; validated by the
    /// controller.
    /// </param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<AccountExplorerReadModel> GetAsync(
        string gameName,
        string tagLine,
        string? platformId,
        CancellationToken ct)
    {
        var normalizedName = gameName.Trim();
        var normalizedTag = tagLine.Trim();
        var query = new AccountExplorerQueryReadModel
        {
            GameName = normalizedName,
            TagLine = normalizedTag,
            Region = platformId
        };

        var accounts = await ResolveAccountsAsync(normalizedName, normalizedTag, platformId, ct);

        if (accounts.Count == 0)
        {
            return await BuildUnknownAsync(query, normalizedName, normalizedTag, platformId, ct);
        }

        // Most recently active row wins, as the public reads disambiguate, so this panel and the site
        // name the same account.
        var account = accounts[0];

        var candidates = await panels.ReadCandidatesAsync(account, ct);
        var mainRows = await panels.ReadMainRowsAsync(account, ct);
        var matchesIngested = await panels.ReadMatchesIngestedAsync(account, mainRows, ct);
        var rankSnapshots = await panels.ReadRankSnapshotsAsync(account.Id, ct);
        var seedRequest = await ReadSeedRequestAsync(account, normalizedName, normalizedTag, ct);

        var hasQueuedCandidate = AccountExplorerVerdict.HasQueuedCandidate(candidates);
        var hasActiveMain = AccountExplorerVerdict.HasActiveMain(mainRows);

        var state = AccountExplorerVerdict.ResolveState(account, mainRows, candidates);

        return new AccountExplorerReadModel
        {
            Query = query,
            State = state,
            StateDetail = AccountExplorerVerdict.DescribeState(state, account, candidates, mainRows, matchesIngested),
            Identity = ToIdentity(account),
            OtherAccountsWithSameRiotId = accounts.Skip(1).Select(ToAccountRef).ToList(),
            Tracking = BuildTracking(
                account, hasActiveMain, hasQueuedCandidate, AccountExplorerVerdict.IsInNewCandidateArm(account, candidates)),
            MatchesIngested = matchesIngested,
            Candidates = candidates,
            SeedRequest = seedRequest,
            Mains = new AccountExplorerMainsReadModel
            {
                Rows = mainRows,
                Thresholds = BuildThresholds()
            },
            RankSnapshots = rankSnapshots
        };
    }

    /// <summary>
    /// Every account carrying this Riot ID, most recently active first. Case-insensitive: Riot IDs
    /// are stored as submitted, and a capitalisation difference must not read as "never
    /// discovered". The patterns are escaped, so this is an exact match modulo case.
    /// </summary>
    private async Task<List<RiotAccount>> ResolveAccountsAsync(
        string gameName,
        string tagLine,
        string? platformId,
        CancellationToken ct)
    {
        var namePattern = LikeEscaping.Escape(gameName);
        var tagPattern = LikeEscaping.Escape(tagLine);

        var query = db.RiotAccounts
            .AsNoTracking()
            .Where(a => EF.Functions.ILike(a.GameName, namePattern, LikeEscaping.EscapeChar)
                        && a.TagLine != null
                        && EF.Functions.ILike(a.TagLine, tagPattern, LikeEscaping.EscapeChar));

        if (platformId is not null)
        {
            query = query.Where(a => a.PlatformId == platformId);
        }

        return await query
            .OrderByDescending(a => a.LastMatchIngestAtUtc ?? a.UpdatedAtUtc)
            .ThenBy(a => a.Id)
            .Take(AccountCollisionCap)
            .ToListAsync(ct);
    }

    /// <summary>
    /// The answer when no account row exists. <c>main_candidates</c> carries no Riot ID, but a manual
    /// seed request stores it as typed: the difference between "we never saw this" and "an operator
    /// asked for it and the resolution failed".
    /// </summary>
    private async Task<AccountExplorerReadModel> BuildUnknownAsync(
        AccountExplorerQueryReadModel query,
        string gameName,
        string tagLine,
        string? platformId,
        CancellationToken ct)
    {
        var seedRequest = await FindSeedRequestByRiotIdAsync(gameName, tagLine, platformId, ct);

        var state = seedRequest is null
            ? AccountPipelineState.NeverDiscovered
            : AccountPipelineState.SeedRequestedOnly;

        var detail = seedRequest is null
            ? "No riot_accounts row and no seed request carries this Riot ID: the pipeline has never "
              + "encountered it. This read never calls Riot, so it cannot say whether the Riot ID exists."
            : $"No riot_accounts row exists yet, but a manual seed request from "
              + $"{AccountExplorerVerdict.Format(seedRequest.RequestedAtUtc)} is on record with status "
              + $"{seedRequest.Status}"
              + (string.IsNullOrWhiteSpace(seedRequest.Error) ? "." : $" ({seedRequest.Error}).");

        return new AccountExplorerReadModel
        {
            Query = query,
            State = state,
            StateDetail = detail,
            SeedRequest = seedRequest,
            Mains = new AccountExplorerMainsReadModel { Thresholds = BuildThresholds() }
        };
    }

    /// <summary>
    /// The manual-seed trail for a resolved account: matched on PUUID first, with a Riot-ID fallback
    /// for a request that failed before it resolved one.
    /// </summary>
    private async Task<SeedRequestReadModel?> ReadSeedRequestAsync(
        RiotAccount account,
        string gameName,
        string tagLine,
        CancellationToken ct)
    {
        var document = await seedRequestStore.GetLatestResolvedForAccountAsync(
            account.Puuid, account.PlatformId, ct);

        return document is not null
            ? SeedRequestQueryService.ToReadModel(document)
            : await FindSeedRequestByRiotIdAsync(gameName, tagLine, account.PlatformId, ct);
    }

    /// <summary>
    /// Newest seed request whose Riot ID (and platform, when given) matches exactly; the store's
    /// search is a contains-match, so the exact pair is filtered here.
    /// </summary>
    private async Task<SeedRequestReadModel?> FindSeedRequestByRiotIdAsync(
        string gameName,
        string tagLine,
        string? platformId,
        CancellationToken ct)
    {
        var documents = await seedRequestStore.GetRecentAsync(
            status: null, search: gameName, limit: SeedRequestScanLimit, ct);

        var match = documents.FirstOrDefault(d =>
            string.Equals(d.GameName, gameName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(d.TagLine, tagLine, StringComparison.OrdinalIgnoreCase)
            && (platformId is null || string.Equals(d.PlatformId, platformId, StringComparison.OrdinalIgnoreCase)));

        return match is null ? null : SeedRequestQueryService.ToReadModel(match);
    }

    private AccountExplorerTrackingReadModel BuildTracking(
        RiotAccount account,
        bool hasActiveMain,
        bool hasQueuedCandidate,
        bool inNewCandidateArm)
    {
        // The real ingest claim gates on Active before membership. An Invalidated account can keep a
        // stale IsMain row, so membership alone would report it tracked under an Invalidated banner:
        // eligibility must agree with the real gate.
        var eligible = account.Status == RiotAccountStatus.Active;

        var trackedVia = eligible
            ? (hasActiveMain, inNewCandidateArm) switch
            {
                (true, true) => AccountTrackingArm.Both,
                (true, false) => AccountTrackingArm.EstablishedMain,
                (false, true) => AccountTrackingArm.QueuedCandidate,
                _ => (AccountTrackingArm?)null
            }
            : null;

        var claimAge = account.MatchIngestClaimedAtUtc is null
            ? (double?)null
            : (timeProvider.GetUtcNow().UtcDateTime - account.MatchIngestClaimedAtUtc.Value).TotalSeconds;

        return new AccountExplorerTrackingReadModel
        {
            IsTracked = trackedVia is not null,
            TrackedVia = trackedVia,
            HasActiveMain = hasActiveMain,
            HasQueuedCandidate = hasQueuedCandidate,
            MatchIngestStatus = account.MatchIngestStatus,
            MatchIngestClaimedAtUtc = account.MatchIngestClaimedAtUtc,
            ClaimAgeSeconds = claimAge,
            LastMatchIngestAtUtc = account.LastMatchIngestAtUtc,
            NeverIngested = account.LastMatchIngestAtUtc is null
        };
    }

    private AccountExplorerMainThresholdsReadModel BuildThresholds()
    {
        var options = mainAnalysisOptions.Value;

        return new AccountExplorerMainThresholdsReadModel
        {
            PlayRateThreshold = options.PlayRateThreshold,
            PlayRateFloor = options.PlayRateFloor,
            OtpPlayRateThreshold = options.OtpPlayRateThreshold,
            MinMatchesToEvaluate = options.MinMatchesToEvaluate,
            EffectiveThresholdNote = EffectiveThresholdNote
        };
    }

    private static AccountExplorerIdentityReadModel ToIdentity(RiotAccount account)
        => new()
        {
            RiotAccountId = account.Id,
            Puuid = account.Puuid,
            GameName = account.GameName,
            TagLine = account.TagLine,
            PlatformId = account.PlatformId,
            ProfileIconId = account.ProfileIconId,
            SummonerLevel = account.SummonerLevel,
            Status = account.Status,
            CreatedAtUtc = account.CreatedAtUtc,
            UpdatedAtUtc = account.UpdatedAtUtc,
            LastProfileSyncAtUtc = account.LastProfileSyncAtUtc,
            LastRankSyncAtUtc = account.LastRankSyncAtUtc,
            LastMainCalcAtUtc = account.LastMainCalcAtUtc,
            LastActivityCheckAtUtc = account.LastActivityCheckAtUtc,
            LastMatchIngestAtUtc = account.LastMatchIngestAtUtc,
            RankScore = account.Score
        };

    private static AccountExplorerAccountRefReadModel ToAccountRef(RiotAccount account)
        => new()
        {
            RiotAccountId = account.Id,
            Puuid = account.Puuid,
            PlatformId = account.PlatformId,
            Status = account.Status,
            LastMatchIngestAtUtc = account.LastMatchIngestAtUtc
        };
}
