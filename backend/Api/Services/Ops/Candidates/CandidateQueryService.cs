using Core.Truemains;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Observability.Ops;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Accounts;
using TrueMain.Services.Sql;

namespace TrueMain.Services.Ops.Candidates;

/// <summary>
/// Read path for the admin Candidates panel. A candidate is discovered from mastery before its
/// account is upserted, so the Riot ID is an optional left join on PUUID. Detail also counts the
/// account's ingested participant rows and surfaces the manual seed request that brought it in.
/// </summary>
public sealed class CandidateQueryService(
    TrueMainDbContext db,
    ISeedRequestStore seedRequestStore)
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;

    /// <summary>
    /// The most rows the pager total counts; a filter matching more answers
    /// <see cref="CandidatesReadModel.TotalCapped"/> with this as the total.
    /// </summary>
    public const int TotalCap = 10_000;

    /// <summary>
    /// A page of main candidates, most relevant first, optionally filtered and searched.
    /// </summary>
    /// <param name="status">
    /// One <c>MainCandidateStatus</c> name, case-insensitive; blank or unknown means all.
    /// </param>
    /// <param name="platformId">
    /// One platform, case-insensitive; blank means all regions.
    /// </param>
    /// <param name="search">
    /// Matches the joined Riot ID, the PUUID, or, when numeric, the champion id. Blank means no search.
    /// </param>
    /// <param name="paging">The page asked for; normalised against this listing's default and cap.</param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<CandidatesReadModel> GetCandidatesAsync(
        string? status,
        string? platformId,
        string? search,
        PageRequest paging,
        CancellationToken ct)
    {
        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);

        // Filters run on main_candidates alone, so the default list never touches riot_accounts until
        // the page is known: the order walks IX_main_candidates_list_order (or its Status-led twin) and
        // stops after the page instead of joining and sorting the whole table. The Riot-ID search is an
        // uncorrelated `Puuid IN (...)`, one hashed pass; Puuid is unique, so it keeps the same rows a
        // join would.
        var candidates = db.MainCandidates.AsNoTracking();

        if (TryParseStatus(status, out var parsedStatus))
        {
            candidates = candidates.Where(candidate => candidate.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(platformId))
        {
            var platform = platformId.Trim().ToUpperInvariant();
            candidates = candidates.Where(candidate => candidate.PlatformId.ToUpper() == platform);
        }

        candidates = ApplySearch(candidates, search);

        // Capped count: an exact count of a wide filter reads the whole table on every page turn. The
        // limit walks the list's own order, the same index scan as the page, and keeps EF from warning
        // about a limit on an unordered query.
        var counted = await InListOrder(candidates).Take(TotalCap + 1).LongCountAsync(ct);
        var totalCapped = counted > TotalCap;

        // Id breaks ties so paging is stable. Offset rather than keyset on purpose: the operator pages by
        // number.
        var pageOfCandidates = InListOrder(candidates)
            .Skip(effective.Skip)
            .Take(effective.PageSize);

        // The account, and its Riot ID, can be absent: the join must not drop the row.
        var rows = await (
                from candidate in pageOfCandidates
                join account in db.RiotAccounts.AsNoTracking()
                    on candidate.Puuid equals account.Puuid into accounts
                from account in accounts.DefaultIfEmpty()
                orderby candidate.Score descending, candidate.DiscoveredAtUtc descending, candidate.Id descending
                select new CandidateRowReadModel
                {
                    Id = candidate.Id,
                    PlatformId = candidate.PlatformId,
                    Puuid = candidate.Puuid,
                    GameName = account != null ? account.GameName : null,
                    TagLine = account != null ? account.TagLine : null,
                    ChampionId = candidate.ChampionId,
                    ChampionPoints = candidate.ChampionPoints,
                    ChampionRankInMasteryTop = candidate.ChampionRankInMasteryTop,
                    Score = candidate.Score,
                    Status = candidate.Status,
                    DiscoveredAtUtc = candidate.DiscoveredAtUtc,
                    ScoredAtUtc = candidate.ScoredAtUtc,
                    ValidatedAtUtc = candidate.ValidatedAtUtc,
                    LastPlayTimeUtc = candidate.LastPlayTimeUtc
                })
            .ToListAsync(ct);

        return new CandidatesReadModel
        {
            Candidates = rows,
            Total = totalCapped ? TotalCap : counted,
            TotalCapped = totalCapped,
            Page = effective.Page,
            PageSize = effective.PageSize
        };
    }

    /// <summary>
    /// The free-text search. A term with a '#' is a Riot ID matched against its two columns, never
    /// against the PUUID or champion id, which cannot contain one. Any other term matches the Riot ID,
    /// the PUUID, or, when it is an integer, the champion id.
    /// </summary>
    private IQueryable<MainCandidate> ApplySearch(IQueryable<MainCandidate> candidates, string? search)
    {
        var (namePart, tagPart) = RiotIdSearchTerm.Split(search);

        if (tagPart is not null)
        {
            var tagPattern = $"%{LikeEscaping.Escape(tagPart)}%";
            var accounts = db.RiotAccounts.AsNoTracking().Where(account =>
                account.TagLine != null
                && EF.Functions.ILike(account.TagLine, tagPattern, LikeEscaping.EscapeChar));

            if (namePart is not null)
            {
                var namePattern = $"%{LikeEscaping.Escape(namePart)}%";
                accounts = accounts.Where(account =>
                    EF.Functions.ILike(account.GameName, namePattern, LikeEscaping.EscapeChar));
            }

            var matchingPuuids = accounts.Select(account => account.Puuid);
            return candidates.Where(candidate => matchingPuuids.Contains(candidate.Puuid));
        }

        if (namePart is null)
        {
            return candidates;
        }

        var pattern = $"%{LikeEscaping.Escape(namePart)}%";
        int? championId = int.TryParse(namePart, out var parsedChampionId) ? parsedChampionId : null;
        var puuidsByRiotId = db.RiotAccounts.AsNoTracking()
            .Where(account =>
                EF.Functions.ILike(account.GameName, pattern, LikeEscaping.EscapeChar)
                || (account.TagLine != null
                    && EF.Functions.ILike(account.TagLine, pattern, LikeEscaping.EscapeChar)))
            .Select(account => account.Puuid);

        return candidates.Where(candidate =>
            puuidsByRiotId.Contains(candidate.Puuid)
            || EF.Functions.ILike(candidate.Puuid, pattern, LikeEscaping.EscapeChar)
            || (championId != null && candidate.ChampionId == championId));
    }

    /// <summary>
    /// Detail for one candidate: its pipeline fields, the account identity, the ingested match count
    /// and the linked seed request, if any. Null when no candidate has the id.
    /// </summary>
    public async Task<CandidateDetailReadModel?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var row = await (
                from mainCandidate in db.MainCandidates.AsNoTracking()
                join account in db.RiotAccounts.AsNoTracking()
                    on mainCandidate.Puuid equals account.Puuid into accounts
                from account in accounts.DefaultIfEmpty()
                where mainCandidate.Id == id
                select new
                {
                    Candidate = mainCandidate,
                    GameName = account != null ? account.GameName : null,
                    TagLine = account != null ? account.TagLine : null
                })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        var candidate = row.Candidate;

        var ingestedMatchCount = await db.MatchParticipants
            .AsNoTracking()
            .LongCountAsync(participant => participant.Puuid == candidate.Puuid, ct);

        // Matched on ResolvedPuuid and platform, so an organically discovered candidate gets none;
        // newest first in case the Riot ID was seeded more than once.
        var seedDocument = await seedRequestStore.GetLatestResolvedForAccountAsync(
            candidate.Puuid, candidate.PlatformId, ct);
        var seedRequest = seedDocument is null
            ? null
            : SeedRequestQueryService.ToReadModel(seedDocument);

        return new CandidateDetailReadModel
        {
            Id = candidate.Id,
            PlatformId = candidate.PlatformId,
            Puuid = candidate.Puuid,
            GameName = row.GameName,
            TagLine = row.TagLine,
            ChampionId = candidate.ChampionId,
            ChampionPoints = candidate.ChampionPoints,
            ChampionRankInMasteryTop = candidate.ChampionRankInMasteryTop,
            Score = candidate.Score,
            Status = candidate.Status,
            DiscoveredAtUtc = candidate.DiscoveredAtUtc,
            ScoredAtUtc = candidate.ScoredAtUtc,
            ValidatedAtUtc = candidate.ValidatedAtUtc,
            LastPlayTimeUtc = candidate.LastPlayTimeUtc,
            IngestedMatchCount = ingestedMatchCount,
            SeedRequest = seedRequest
        };
    }

    /// <summary>
    /// Most-relevant first, the order <c>IX_main_candidates_list_order</c> and its
    /// Status-led twin serve; shared by the capped total and the page.
    /// </summary>
    private static IOrderedQueryable<MainCandidate> InListOrder(IQueryable<MainCandidate> candidates)
        => candidates
            .OrderByDescending(candidate => candidate.Score)
            .ThenByDescending(candidate => candidate.DiscoveredAtUtc)
            .ThenByDescending(candidate => candidate.Id);

    private static bool TryParseStatus(string? status, out MainCandidateStatus parsed)
    {
        parsed = default;
        return !string.IsNullOrWhiteSpace(status)
            && Enum.TryParse(status.Trim(), ignoreCase: true, out parsed)
            && Enum.IsDefined(parsed);
    }
}
