using Core.Lol.Map;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.Matches;

/// <summary>
/// Read path for the match history (<c>GET /truemains/{nameTag}/matches</c>): resolves the
/// account, pages the player's matches, and hands the page's keys to
/// <see cref="MatchSummaryHydrator"/>.
/// </summary>
public sealed class MatchSummariesQueryService(
    TrueMainDbContext db,
    TruemainAccountResolver resolver,
    MatchSummaryHydrator hydrator,
    ILogger<MatchSummariesQueryService> logger)
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;
    private const string Surface = "match-summaries";

    /// <summary>
    /// A page of the player's matches, newest first. Pages are 1-indexed and clamped; optional
    /// <paramref name="position"/> and <paramref name="championId"/> narrow to matches where the
    /// player played that lane or champion. Null when the name tag is malformed or no account matches.
    /// </summary>
    public async Task<MatchSummariesResponse?> GetAsync(
        string nameTag,
        PageRequest paging,
        string? position,
        int? championId,
        CancellationToken ct)
    {
        // Anything but a Riot lane string clamps to null, so a bogus parameter cannot wedge the filter.
        var normalizedPosition = LanePositions.Normalize(position);

        var championFilter = championId is > 0 ? championId : null;

        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);

        // One predicate for the count and the page, so they never disagree about which matches belong to
        // this player; the total lets the frontend paginate when it lands on a deep page. Old Arena
        // (CHERRY) rows stay on disk on purpose but out of the feed. The filters apply to the self
        // participant.
        var matchesQuery = db.Matches
            .AsNoTracking()
            .Where(m => m.GameMode != "CHERRY")
            .Where(m => m.Participants.Any(p =>
                p.Puuid == account.Puuid
                && (championFilter == null || p.ChampionId == championFilter)
                && (normalizedPosition == null || p.TeamPosition == normalizedPosition)));

        var liveTotal = await matchesQuery.CountAsync(ct);

        var truncatedSeats = TruncatedSeatsOf(account.Id, championFilter, normalizedPosition);
        var total = liveTotal + await truncatedSeats.CountAsync(ct);
        if (total == 0)
        {
            // The same clamped page as the past-end branch, so an empty result and an out-of-range one report
            // the same page.
            return new MatchSummariesResponse
            {
                Matches = Array.Empty<MatchSummaryReadModel>(),
                Page = effective.Page,
                PageSize = effective.PageSize,
                Total = 0,
            };
        }

        // The page carries the self participant id, so hydration needs no second lookup. Offset paging on
        // purpose: the depth is one player's history, the count already reads every row the slice could
        // skip, and no index yields the matches pre-sorted. The id tie-break keeps pages stable.
        var skip = effective.Skip;
        var pageKeys = await matchesQuery
            .OrderByDescending(m => m.GameStartTimeUtc)
            .ThenByDescending(m => m.Id)
            .Skip(skip)
            .Take(effective.PageSize)
            .Select(m => new
            {
                MatchId = m.Id,
                ParticipantId = m.Participants
                    .Where(p => p.Puuid == account.Puuid)
                    .Select(p => (int?)p.ParticipantId)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        var keys = new List<MatchSummaryKey>(pageKeys.Count);
        foreach (var row in pageKeys)
        {
            if (row.ParticipantId is null)
            {
                logger.LogWarning(
                    "{Surface} match missing self participant match_id={MatchId} puuid={Puuid}",
                    Surface, row.MatchId, account.Puuid);
                continue;
            }

            keys.Add(new MatchSummaryKey(row.MatchId, row.ParticipantId.Value));
        }

        var hydrated = await hydrator.HydrateAsync(keys, ct);

        var matches = keys
            .Select(key => hydrated.TryGetValue(key, out var summary) ? summary : null)
            .Where(summary => summary is not null)
            .Select(summary => summary!)
            .ToList();

        // The page's rest, past the live games. A page past the last comes back empty with the real
        // total, so the pagination control still resolves.
        matches.AddRange(await ReadTruncatedPageAsync(
            truncatedSeats, Math.Max(0, skip - liveTotal), effective.PageSize - pageKeys.Count, ct));

        return new MatchSummariesResponse
        {
            Matches = matches,
            Page = effective.Page,
            PageSize = effective.PageSize,
            Total = total,
        };
    }

    /// <summary>
    /// A player's games past match retention, which follow the live ones: retention only truncates
    /// what left the window. Keyed on the account, the only key a truncated seat keeps.
    /// </summary>
    private IQueryable<TruncatedMatchSeat> TruncatedSeatsOf(Guid accountId, int? championId, string? position)
        => db.TruncatedMatchSeats
            .AsNoTracking()
            .Where(seat => seat.RiotAccountId == accountId
                && (championId == null || seat.ChampionId == championId)
                && (position == null || seat.TeamPosition == position));

    private async Task<IReadOnlyList<MatchSummaryReadModel>> ReadTruncatedPageAsync(
        IQueryable<TruncatedMatchSeat> seats,
        int skip,
        int take,
        CancellationToken ct)
    {
        if (take <= 0)
        {
            return [];
        }

        var page = await seats
            .OrderByDescending(seat => seat.GameStartTimeUtc)
            .ThenByDescending(seat => seat.MatchId)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);
        return await TruncatedMatchSummaries.ReadAsync(db, page, ct);
    }
}
