using Core.Lol.Performance;
using Core.Lol.Ranking;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.Identity;
using TrueMain.Services.Truemains.PlayerChampions;

namespace TrueMain.Services.Truemains.Matches;

/// <summary>
/// Read path for the match detail page (<c>GET /truemains/{nameTag}/matches/{matchId}</c>): the
/// header, all ten participants with build, skill order and runes, the timeline snapshots, the
/// early kill positions and the nearest rank snapshot per tracked account, handed to
/// <see cref="MatchDetailHydrator"/>, which derives the rates, laning diffs and accolades server
/// side.
/// </summary>
/// <remarks>
/// No team objectives and no ward counts: only data the database has. The <see cref="PerformanceScore"/>
/// inputs come from <see cref="PerformanceInputs"/>, shared with the match history so a collapsed
/// row and this payload cannot disagree.
/// </remarks>
public sealed class MatchDetailQueryService(
    TrueMainDbContext db,
    TruemainAccountResolver resolver)
{
    /// <summary>
    /// Half-width of the window the nearest rank snapshot is looked up in. Snapshots are kept one per
    /// account per UTC day and never expire, so an unbounded lookup grows every season, times ten
    /// participants. An account with nothing in the window falls back to the wide search rather than
    /// losing its badge.
    /// </summary>
    private static readonly TimeSpan RankSnapshotWindow = TimeSpan.FromDays(14);

    /// <summary>
    /// Loads the full detail payload of one match, every participant included.
    /// <paramref name="nameTag"/> (<c>gameName-tagLine</c>) only scopes the route but must resolve to
    /// an account that played the match. Null when the name tag is malformed, no account matches, or
    /// the match is unknown or not one this account played.
    /// </summary>
    public async Task<MatchDetailReadModel?> GetAsync(string nameTag, string matchId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            return null;
        }

        // The account must have played this match, so a stray match id under someone else's slug 404s
        // instead of leaking a game the player wasn't in.
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        var match = await db.Matches
            .AsNoTracking()
            .Where(m => m.Id == matchId)
            .Select(m => new
            {
                m.Id,
                m.QueueId,
                m.GameMode,
                m.GameStartTimeUtc,
                m.GameDurationSeconds,
                m.GameVersion,
            })
            .FirstOrDefaultAsync(ct);

        if (match is null)
        {
            return null;
        }

        // Full entities: ItemEvents and SkillEvents are owned JSON collections.
        var participants = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.MatchId == matchId)
            .ToListAsync(ct);

        if (participants.Count == 0)
        {
            return null;
        }

        if (participants.All(p => p.Puuid != account.Puuid))
        {
            return null;
        }

        var trackedAccountIds = participants
            .Where(p => p.RiotAccountId.HasValue)
            .Select(p => p.RiotAccountId!.Value)
            .Distinct()
            .ToList();

        var participantModels = MatchDetailHydrator.HydrateParticipants(
            participants,
            match.GameDurationSeconds,
            await LoadPerkRowsAsync(matchId, ct),
            await LoadMarksAsync(matchId, ct),
            await LoadNearestRanksAsync(trackedAccountIds, match.GameStartTimeUtc, ct),
            await LoadAccountNamesAsync(trackedAccountIds, ct));

        return new MatchDetailReadModel
        {
            MatchId = match.Id,
            QueueId = match.QueueId,
            GameMode = match.GameMode,
            GameStartTimeUtc = match.GameStartTimeUtc,
            GameDurationSeconds = match.GameDurationSeconds,
            GameVersion = match.GameVersion,
            Participants = participantModels,
        };
    }

    private async Task<List<MatchDetailHydrator.PerkRow>> LoadPerkRowsAsync(string matchId, CancellationToken ct)
    {
        // Full rune pages; the hydrator applies the final ordering.
        return await (
            from pps in db.ParticipantPerkSelections.AsNoTracking()
            join cat in db.PerkSelectionCatalogs.AsNoTracking()
                on pps.PerkSelectionCatalogId equals cat.Id
            where pps.MatchId == matchId
            select new MatchDetailHydrator.PerkRow(
                pps.ParticipantId,
                cat.StyleId,
                cat.SelectionIndex,
                cat.PerkId)).ToListAsync(ct);
    }

    private async Task<Dictionary<(int ParticipantId, int Minute), TimelineMark>> LoadMarksAsync(
        string matchId, CancellationToken ct)
    {
        // Snapshots at every canonical mark: they feed `laning15` and the performance score's lead
        // components, which grade the whole curve. Shaped into TimelineMark in memory, so the struct
        // never has to survive an EF projection.
        var snapshots = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => s.MatchId == matchId)
            .Select(s => new
            {
                s.ParticipantId,
                s.IntervalMinute,
                Cs = s.MinionsKilled + s.JungleMinionsKilled,
                s.TotalGold,
                s.Xp,
            })
            .ToListAsync(ct);

        // (participant, minute) is unique in the schema; GroupBy tolerates an anomalous duplicate
        // rather than failing the request.
        return snapshots
            .GroupBy(s => (s.ParticipantId, Minute: s.IntervalMinute))
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var row = g.First();
                    return new TimelineMark(
                        row.ParticipantId, row.IntervalMinute, row.Cs, row.TotalGold, row.Xp);
                });
    }

    private async Task<Dictionary<Guid, MatchDetailRankReadModel>> LoadNearestRanksAsync(
        List<Guid> trackedAccountIds, DateTime gameStart, CancellationToken ct)
    {
        if (trackedAccountIds.Count == 0)
        {
            return [];
        }

        // EF cannot translate the abs-diff ordering, so candidate rows are reduced in memory, but only
        // those inside a window around the game: a followed account accumulates one snapshot a day.
        var rankRows = await LoadRankSnapshotsAsync(
            trackedAccountIds,
            gameStart - RankSnapshotWindow,
            gameStart + RankSnapshotWindow,
            ct);

        // Fallback for accounts the window missed: a rarely refreshed account's closest snapshot can be
        // months away, and dropping its badge would be a regression.
        var coveredAccountIds = rankRows.Select(s => s.RiotAccountId).ToHashSet();
        var uncoveredAccountIds = trackedAccountIds.Where(id => !coveredAccountIds.Contains(id)).ToList();
        if (uncoveredAccountIds.Count > 0)
        {
            rankRows.AddRange(await LoadRankSnapshotsAsync(uncoveredAccountIds, null, null, ct));
        }

        return rankRows
            .GroupBy(s => s.RiotAccountId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var nearest = g
                        .OrderBy(s => Math.Abs((s.CapturedAtUtc - gameStart).Ticks))
                        .ThenByDescending(s => s.CapturedAtUtc)
                        .First();
                    return new MatchDetailRankReadModel
                    {
                        Tier = nearest.Tier.ToRiotName(),
                        Division = nearest.Division.ToRiotName(),
                        LeaguePoints = nearest.LeaguePoints,
                    };
                });
    }

    private async Task<Dictionary<Guid, (string GameName, string? TagLine)>> LoadAccountNamesAsync(
        List<Guid> trackedAccountIds, CancellationToken ct)
    {
        // Riot ids of the tracked participants, so the scoreboard can link to their profiles.
        return trackedAccountIds.Count == 0
            ? new Dictionary<Guid, (string GameName, string? TagLine)>()
            : await db.RiotAccounts
                .AsNoTracking()
                .Where(a => trackedAccountIds.Contains(a.Id))
                .Select(a => new { a.Id, a.GameName, a.TagLine })
                .ToDictionaryAsync(a => a.Id, a => (a.GameName, a.TagLine), ct);
    }

    /// <summary>
    /// Rank snapshots of the given accounts, optionally within a capture window; a null bound is
    /// unbounded on that side.
    /// </summary>
    private async Task<List<RankSnapshotRow>> LoadRankSnapshotsAsync(
        IReadOnlyList<Guid> accountIds,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken ct)
    {
        return await RankSnapshotsQuery(db, accountIds, fromUtc, toUtc).ToListAsync(ct);
    }

    /// <summary>
    /// The query behind <see cref="LoadRankSnapshotsAsync"/>, exposed so a test can assert the window
    /// reaches SQL as a range predicate.
    /// </summary>
    internal static IQueryable<RankSnapshotRow> RankSnapshotsQuery(
        TrueMainDbContext db,
        IReadOnlyList<Guid> accountIds,
        DateTime? fromUtc,
        DateTime? toUtc)
    {
        return db.RankSnapshots
            .AsNoTracking()
            .Where(s => accountIds.Contains(s.RiotAccountId)
                && (fromUtc == null || s.CapturedAtUtc >= fromUtc)
                && (toUtc == null || s.CapturedAtUtc <= toUtc))
            .Select(s => new RankSnapshotRow(
                s.RiotAccountId,
                s.CapturedAtUtc,
                s.Tier,
                s.Division,
                s.LeaguePoints));
    }

    internal sealed record RankSnapshotRow(
        Guid RiotAccountId,
        DateTime CapturedAtUtc,
        RankTier Tier,
        RankDivision Division,
        int LeaguePoints);
}
