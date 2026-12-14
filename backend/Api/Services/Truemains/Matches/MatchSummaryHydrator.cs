using Core.Lol.Performance;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.PlayerChampions;

namespace TrueMain.Services.Truemains.Matches;

/// <summary>
/// One (match, participant) to render as a collapsed row; the participant is the row's "self",
/// whose KDA, items, spells and score the row shows.
/// </summary>
public readonly record struct MatchSummaryKey(string MatchId, int ParticipantId);

/// <summary>
/// Turns (match, participant) keys into collapsed <see cref="MatchSummaryReadModel"/> rows, shared
/// so several surfaces render the same row. Every participant of each match is graded with
/// <see cref="PerformanceScore"/> on the detail page's inputs, so a row's score, placement and
/// MVP/ACE badge never disagree with what expanding it shows.
/// </summary>
/// <remarks>
/// Callers: <see cref="MatchSummariesQueryService"/> (one player's keys) and the composition
/// provenance drawer (keys from the similarity selection, ten different pilots). Cost is bounded
/// by the key count: callers page before hydrating.
/// </remarks>
public sealed class MatchSummaryHydrator(
    TrueMainDbContext db,
    ILogger<MatchSummaryHydrator> logger)
{
    public async Task<IReadOnlyDictionary<MatchSummaryKey, MatchSummaryReadModel>> HydrateAsync(
        IReadOnlyCollection<MatchSummaryKey> keys,
        CancellationToken ct)
    {
        if (keys.Count == 0)
        {
            return new Dictionary<MatchSummaryKey, MatchSummaryReadModel>();
        }

        var matchIds = keys.Select(k => k.MatchId).Distinct().ToList();
        var selfParticipantIds = keys.Select(k => k.ParticipantId).Distinct().ToList();

        var matchRows = await LoadMatchRowsAsync(matchIds, ct);
        var participants = await LoadParticipantsAsync(matchIds, ct);
        var accountsById = await LoadAccountNamesAsync(participants, ct);
        var keystoneByKey = await LoadSelfKeystonesAsync(matchIds, selfParticipantIds, ct);
        var marksByMatch = await LoadMarksByMatchAsync(matchIds, ct);

        var participantsByMatch = participants
            .GroupBy(p => p.MatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var summaries = new Dictionary<MatchSummaryKey, MatchSummaryReadModel>(keys.Count);
        foreach (var key in keys)
        {
            if (summaries.ContainsKey(key))
            {
                continue;
            }

            if (!matchRows.TryGetValue(key.MatchId, out var match)
                || !participantsByMatch.TryGetValue(key.MatchId, out var partList))
            {
                logger.LogWarning(
                    "match-summary hydration has no participant rows match_id={MatchId}",
                    key.MatchId);
                continue;
            }

            var self = partList.FirstOrDefault(p => p.ParticipantId == key.ParticipantId);
            if (self is null)
            {
                logger.LogWarning(
                    "match-summary hydration missing self participant match_id={MatchId} participant_id={ParticipantId}",
                    key.MatchId, key.ParticipantId);
                continue;
            }

            summaries[key] = BuildSummary(
                match,
                self,
                partList,
                marksByMatch.TryGetValue(match.Id, out var mm) ? mm : PerformanceInputs.NoMarks,
                keystoneByKey,
                accountsById);
        }

        return summaries;
    }

    private async Task<Dictionary<string, MatchRow>> LoadMatchRowsAsync(List<string> matchIds, CancellationToken ct)
    {
        return await db.Matches
            .AsNoTracking()
            .Where(m => matchIds.Contains(m.Id))
            .Select(m => new MatchRow(
                m.Id,
                m.QueueId,
                m.GameMode,
                m.GameStartTimeUtc,
                m.GameDurationSeconds))
            .ToDictionaryAsync(m => m.Id, ct);
    }

    private async Task<List<ParticipantRow>> LoadParticipantsAsync(List<string> matchIds, CancellationToken ct)
    {
        // Every participant of the requested matches, in one round trip: self stats, versus thumbnails,
        // team kills and MVP/ACE all need them.
        return await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId))
            .Select(p => new ParticipantRow(
                p.MatchId,
                p.ParticipantId,
                p.RiotAccountId,
                p.ChampionId,
                p.ChampLevel,
                p.TeamId,
                p.TeamPosition,
                p.Win,
                p.Kills,
                p.Deaths,
                p.Assists,
                p.TotalMinionsKilled + p.NeutralMinionsKilled,
                p.TotalDamageDealtToChampions,
                p.GoldEarned,
                p.VisionScore,
                p.Item0,
                p.Item1,
                p.Item2,
                p.Item3,
                p.Item4,
                p.Item5,
                p.TrinketItemId,
                p.RoleBoundItemId,
                p.PrimaryStyleId,
                p.SubStyleId,
                p.Summoner1Id,
                p.Summoner2Id))
            .ToListAsync(ct);
    }

    private async Task<Dictionary<Guid, (string GameName, string? TagLine)>> LoadAccountNamesAsync(
        List<ParticipantRow> participants, CancellationToken ct)
    {
        // Name and tag for the participants with a RiotAccountId; the others stay anonymous.
        var participantAccountIds = participants
            .Where(p => p.RiotAccountId.HasValue)
            .Select(p => p.RiotAccountId!.Value)
            .Distinct()
            .ToList();

        return participantAccountIds.Count == 0
            ? new Dictionary<Guid, (string GameName, string? TagLine)>()
            : await db.RiotAccounts
                .AsNoTracking()
                .Where(a => participantAccountIds.Contains(a.Id))
                .Select(a => new { a.Id, a.GameName, a.TagLine })
                .ToDictionaryAsync(a => a.Id, a => (a.GameName, a.TagLine), ct);
    }

    private async Task<Dictionary<(string MatchId, int ParticipantId, int StyleId), int>> LoadSelfKeystonesAsync(
        List<string> matchIds, List<int> selfParticipantIds, CancellationToken ct)
    {
        // Keystone of the self participants: slot 0 of the primary tree. The (match, participant) filter
        // is a rectangle, not the exact pair set, so keys spanning many participant ids (the composition
        // drawer's) over-fetch rows nobody asked about. Still correct: the dictionary is keyed on the
        // exact triple, so those rows are never looked up. A caller for whom that fan-out costs too much
        // should narrow to the true pair set.
        var keystoneRows = await (
            from mp in db.MatchParticipants.AsNoTracking()
            join pps in db.ParticipantPerkSelections.AsNoTracking()
                on new { mp.MatchId, mp.ParticipantId } equals new { pps.MatchId, pps.ParticipantId }
            join cat in db.PerkSelectionCatalogs.AsNoTracking()
                on pps.PerkSelectionCatalogId equals cat.Id
            where matchIds.Contains(mp.MatchId)
                  && selfParticipantIds.Contains(mp.ParticipantId)
                  && cat.SelectionIndex == 0
                  && cat.StyleId == mp.PrimaryStyleId
            select new
            {
                mp.MatchId,
                mp.ParticipantId,
                cat.StyleId,
                cat.PerkId,
            }).ToListAsync(ct);

        // (MatchId, ParticipantId, StyleId) is not unique in the schema: the catalog allows two slot-0
        // rows of one style with distinct PerkId. GroupBy tolerates them where ToDictionary would throw,
        // and ordering by PerkId makes the shown keystone deterministic despite the unordered query.
        var keystoneByKey = keystoneRows
            .GroupBy(r => (r.MatchId, r.ParticipantId, r.StyleId))
            .ToDictionary(g => g.Key, g => g.OrderBy(r => r.PerkId).First().PerkId);

        return keystoneByKey;
    }

    private async Task<Dictionary<string, IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark>>> LoadMarksByMatchAsync(
        List<string> matchIds, CancellationToken ct)
    {
        // Timeline marks and early kill positions, one round trip each: the timeline half of the score's
        // inputs, indexed on (MatchId, ParticipantId) and bounded by the key count.
        var marks = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => matchIds.Contains(s.MatchId))
            .Select(s => new
            {
                s.MatchId,
                s.ParticipantId,
                s.IntervalMinute,
                Cs = s.MinionsKilled + s.JungleMinionsKilled,
                s.TotalGold,
                s.Xp,
            })
            .ToListAsync(ct);

        var marksByMatch = marks
            .GroupBy(r => r.MatchId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark>)g
                    .GroupBy(r => (r.ParticipantId, Minute: r.IntervalMinute))
                    .ToDictionary(
                        inner => inner.Key,
                        inner =>
                        {
                            var row = inner.First();
                            return new TimelineMark(
                                row.ParticipantId, row.IntervalMinute, row.Cs, row.TotalGold, row.Xp);
                        }));

        return marksByMatch;
    }

    private static MatchSummaryReadModel BuildSummary(
        MatchRow match,
        ParticipantRow self,
        List<ParticipantRow> partList,
        IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> matchMarks,
        IReadOnlyDictionary<(string MatchId, int ParticipantId, int StyleId), int> keystoneByKey,
        IReadOnlyDictionary<Guid, (string GameName, string? TagLine)> accountsById)
    {
        var teamKills = partList
            .Where(p => p.TeamId == self.TeamId)
            .Sum(p => p.Kills);
        var killParticipation = teamKills == 0
            ? 0d
            : (double)(self.Kills + self.Assists) / teamKills;

        // Grade all ten with the real scorer and rank the match; MVP/ACE and placement come from that
        // ranking, so the row and the detail panel tell the same story.
        var placements = MatchScoring.Rank(BuildMatchInputs(
            partList, match.GameDurationSeconds, matchMarks));

        var selfPlacement = placements[self.ParticipantId];

        keystoneByKey.TryGetValue((self.MatchId, self.ParticipantId, self.PrimaryStyleId), out var keystoneId);

        var participantList = partList
            .OrderBy(p => p.TeamId)
            .ThenBy(p => p.ParticipantId)
            .Select(p =>
            {
                string? gameName = null;
                string? tagLine = null;
                if (p.RiotAccountId.HasValue
                    && accountsById.TryGetValue(p.RiotAccountId.Value, out var acc))
                {
                    gameName = acc.GameName;
                    tagLine = acc.TagLine;
                }
                return new MatchSummaryParticipantReadModel
                {
                    ChampionId = p.ChampionId,
                    TeamId = p.TeamId,
                    // Riot leaves TeamPosition empty on modes without roles; null keeps the JSON a clean tri-state.
                    Position = string.IsNullOrEmpty(p.TeamPosition) ? null : p.TeamPosition,
                    GameName = gameName,
                    TagLine = tagLine,
                };
            })
            .ToList();

        return new MatchSummaryReadModel
        {
            MatchId = match.Id,
            QueueId = match.QueueId,
            GameMode = match.GameMode,
            GameStartTimeUtc = match.GameStartTimeUtc,
            GameDurationSeconds = match.GameDurationSeconds,
            Self = new MatchSummarySelfReadModel
            {
                ChampionId = self.ChampionId,
                ChampionLevel = self.ChampLevel,
                Summoner1Id = self.Summoner1Id,
                Summoner2Id = self.Summoner2Id,
                PrimaryStyleId = self.PrimaryStyleId,
                SubStyleId = self.SubStyleId,
                KeystoneId = keystoneId,
                Kills = self.Kills,
                Deaths = self.Deaths,
                Assists = self.Assists,
                Cs = self.Cs,
                KillParticipation = killParticipation,
                Items = new[]
                {
                    self.Item0, self.Item1, self.Item2,
                    self.Item3, self.Item4, self.Item5,
                },
                TrinketItemId = self.TrinketItemId,
                RoleBoundItemId = self.RoleBoundItemId ?? 0,
                TeamId = self.TeamId,
                Position = string.IsNullOrEmpty(self.TeamPosition) ? null : self.TeamPosition,
                Win = self.Win,
                LpDelta = null,
                PerformanceScore = selfPlacement.Score,
                Placement = selfPlacement.Placement,
                IsMvp = selfPlacement.IsMvp,
                IsAce = selfPlacement.IsAce,
            },
            Participants = participantList,
        };
    }

    /// <summary>
    /// The scoring inputs of every participant of one match, through the shared input builder, so
    /// this feed and the detail page score the same game identically.
    /// </summary>
    /// <param name="partList">All participants of the match.</param>
    /// <param name="durationSeconds">Game length in seconds; 0 disables the per-minute components.</param>
    /// <param name="marks">Timeline marks of the match, keyed by (participant, minute).</param>
    private static IReadOnlyList<(ScoredParticipant Participant, PerformanceScoreInput Input)> BuildMatchInputs(
        List<ParticipantRow> partList,
        int durationSeconds,
        IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> marks)
    {
        var scored = partList
            .Select(p => new ScoredParticipant(
                p.ParticipantId,
                p.TeamId,
                p.TeamPosition,
                p.Win,
                p.Kills,
                p.Deaths,
                p.Assists,
                p.Cs,
                p.DamageToChampions,
                p.GoldEarned,
                p.VisionScore))
            .ToList();

        return PerformanceInputs.BuildMatchInputs(scored, durationSeconds, marks);
    }

    private sealed record MatchRow(
        string Id,
        int QueueId,
        string GameMode,
        DateTime GameStartTimeUtc,
        int GameDurationSeconds);

    private sealed record ParticipantRow(
        string MatchId,
        int ParticipantId,
        Guid? RiotAccountId,
        int ChampionId,
        int ChampLevel,
        int TeamId,
        string? TeamPosition,
        bool Win,
        int Kills,
        int Deaths,
        int Assists,
        int Cs,
        int DamageToChampions,
        int GoldEarned,
        int VisionScore,
        int Item0,
        int Item1,
        int Item2,
        int Item3,
        int Item4,
        int Item5,
        int TrinketItemId,
        int? RoleBoundItemId,
        int PrimaryStyleId,
        int SubStyleId,
        int Summoner1Id,
        int Summoner2Id);
}
