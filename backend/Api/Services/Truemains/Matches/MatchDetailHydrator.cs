using Core.Lol.Performance;
using Data.Entities;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.PlayerChampions;

namespace TrueMain.Services.Truemains.Matches;

/// <summary>
/// The projection half of the match detail page: turns the rows
/// <see cref="MatchDetailQueryService"/> loaded into the ten
/// <see cref="MatchDetailParticipantReadModel"/>s, with the per-minute rates, KP%, laning diffs,
/// first-to-level-2 flag, ordered rune page and accolades. Pure, so what the page shows is
/// testable apart from the reads; scoring goes through <see cref="PerformanceInputs"/>, shared
/// with the match history.
/// </summary>
internal static class MatchDetailHydrator
{
    private const int LaningIntervalMinute = 15;

    /// <summary>
    /// Every participant of one match, by team then participant id. <paramref name="accountsById"/>
    /// and <paramref name="rankByAccount"/> are keyed by tracked account id; an untracked participant
    /// gets no name tag and no rank.
    /// </summary>
    public static List<MatchDetailParticipantReadModel> HydrateParticipants(
        List<MatchParticipant> participants,
        int gameDurationSeconds,
        IReadOnlyList<PerkRow> perkRows,
        IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> marksByKey,
        IReadOnlyDictionary<Guid, MatchDetailRankReadModel> rankByAccount,
        IReadOnlyDictionary<Guid, (string GameName, string? TagLine)> accountsById)
    {
        // Ordered per participant below, where its PrimaryStyleId is known: SelectionIndex resets within
        // each tree, so it alone cannot order across trees.
        var perkRowsByParticipant = perkRows
            .GroupBy(r => r.ParticipantId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // For the displayed KP%; the score's share components fold their own totals.
        var teamKills = participants
            .GroupBy(p => p.TeamId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Kills));

        var durationMinutes = gameDurationSeconds > 0
            ? gameDurationSeconds / 60d
            : 0d;

        // Used for first-to-2; the shared input builder resolves the same pairing for the lead curve.
        var opponentByParticipant = BuildOpponentMap(participants);

        // The payload's `laning15` is the @15 point of the lead curve the score consumes, so the two
        // cannot diverge.
        var scoringInputs = PerformanceInputs.BuildMatchInputs(
            participants.Select(ScoredParticipantOf).ToList(), gameDurationSeconds, marksByKey);

        var laning15ByParticipant = scoringInputs.ToDictionary(
            built => built.Participant.ParticipantId,
            built => Laning15Of(built.Input.LaneLeads));

        var placementByParticipant = MatchScoring.Rank(scoringInputs);

        return participants
            .OrderBy(p => p.TeamId)
            .ThenBy(p => p.ParticipantId)
            .Select(p =>
            {
                var cs = p.TotalMinionsKilled + p.NeutralMinionsKilled;

                var sideKills = teamKills.TryGetValue(p.TeamId, out var tk) ? tk : 0;
                var kp = sideKills == 0
                    ? 0d
                    : (double)(p.Kills + p.Assists) / sideKills;

                string? gameName = null;
                string? tagLine = null;
                MatchDetailRankReadModel? rank = null;
                if (p.RiotAccountId.HasValue)
                {
                    if (accountsById.TryGetValue(p.RiotAccountId.Value, out var acc))
                    {
                        gameName = acc.GameName;
                        tagLine = acc.TagLine;
                    }
                    rankByAccount.TryGetValue(p.RiotAccountId.Value, out rank);
                }

                opponentByParticipant.TryGetValue(p.ParticipantId, out var opponent);

                var laning15 = laning15ByParticipant[p.ParticipantId];
                var firstToTwo = ComputeFirstToLevelTwo(p, opponent);

                var runes = OrderedRunes(
                    p, perkRowsByParticipant.TryGetValue(p.ParticipantId, out var rs) ? rs : []);

                var keystoneId = runes
                    .Where(r => r.StyleId == p.PrimaryStyleId && r.SelectionIndex == 0)
                    .Select(r => r.PerkId)
                    .DefaultIfEmpty(0)
                    .First();

                return new MatchDetailParticipantReadModel
                {
                    ParticipantId = p.ParticipantId,
                    ChampionId = p.ChampionId,
                    ChampLevel = p.ChampLevel,
                    SummonerName = p.SummonerName,
                    GameName = gameName,
                    TagLine = tagLine,
                    TeamId = p.TeamId,
                    TeamPosition = p.TeamPosition,
                    Win = p.Win,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    Items = new[] { p.Item0, p.Item1, p.Item2, p.Item3, p.Item4, p.Item5 },
                    TrinketItemId = p.TrinketItemId,
                    RoleBoundItemId = p.RoleBoundItemId ?? 0,
                    Summoner1Id = p.Summoner1Id,
                    Summoner2Id = p.Summoner2Id,
                    PrimaryStyleId = p.PrimaryStyleId,
                    SubStyleId = p.SubStyleId,
                    KeystoneId = keystoneId,
                    TotalDamageDealtToChampions = p.TotalDamageDealtToChampions,
                    VisionScore = p.VisionScore,
                    GoldEarned = p.GoldEarned,
                    Cs = cs,
                    Rank = rank,
                    KillParticipation = kp,
                    CsPerMin = PerMin(cs, durationMinutes),
                    DamagePerMin = PerMin(p.TotalDamageDealtToChampions, durationMinutes),
                    GoldPerMin = PerMin(p.GoldEarned, durationMinutes),
                    VisionPerMin = PerMin(p.VisionScore, durationMinutes),
                    PerformanceScore = placementByParticipant[p.ParticipantId].Score,
                    Placement = placementByParticipant[p.ParticipantId].Placement,
                    IsMvp = placementByParticipant[p.ParticipantId].IsMvp,
                    IsAce = placementByParticipant[p.ParticipantId].IsAce,
                    Laning15 = laning15,
                    FirstToLevelTwo = firstToTwo,
                    Runes = runes,
                    StatPerkOffense = p.PerksOffense,
                    StatPerkFlex = p.PerksFlex,
                    StatPerkDefense = p.PerksDefense,
                    ItemEvents = ItemEventsOf(p),
                    SkillEvents = SkillEventsOf(p),
                };
            })
            .ToList();
    }

    private static ScoredParticipant ScoredParticipantOf(MatchParticipant p) => new(
        p.ParticipantId,
        p.TeamId,
        p.TeamPosition,
        p.Win,
        p.Kills,
        p.Deaths,
        p.Assists,
        p.TotalMinionsKilled + p.NeutralMinionsKilled,
        p.TotalDamageDealtToChampions,
        p.GoldEarned,
        p.VisionScore);

    private static List<MatchDetailRuneReadModel> OrderedRunes(MatchParticipant p, List<PerkRow> rows)
        => rows
            // Primary tree first: SelectionIndex resets per tree, so the primary-style flag leads the sort.
            .OrderBy(r => r.StyleId == p.PrimaryStyleId ? 0 : 1)
            .ThenBy(r => r.SelectionIndex)
            .ThenBy(r => r.PerkId)
            .Select(r => new MatchDetailRuneReadModel
            {
                StyleId = r.StyleId,
                SelectionIndex = r.SelectionIndex,
                PerkId = r.PerkId,
            })
            .ToList();

    private static List<MatchDetailItemEventReadModel> ItemEventsOf(MatchParticipant p)
        => p.ItemEvents
            .OrderBy(e => e.TimestampMs)
            .Select(e => new MatchDetailItemEventReadModel
            {
                TimestampMs = e.TimestampMs,
                EventType = e.EventType,
                ItemId = e.ItemId,
                BeforeId = e.BeforeId,
                AfterId = e.AfterId,
            })
            .ToList();

    private static List<MatchDetailSkillEventReadModel> SkillEventsOf(MatchParticipant p)
        => p.SkillEvents
            .OrderBy(e => e.TimestampMs)
            .Select(e => new MatchDetailSkillEventReadModel
            {
                TimestampMs = e.TimestampMs,
                SkillSlot = e.SkillSlot,
            })
            .ToList();

    private static double PerMin(int value, double minutes)
        => minutes <= 0 ? 0d : value / minutes;

    /// <summary>
    /// Each participant's lane opponent: the other team's participant on the same non-empty
    /// <c>TeamPosition</c>, only when there is exactly one, as
    /// <see cref="PerformanceInputs.FindLaneOpponent"/> rules, so first-to-level-2 and the lead curve
    /// talk about the same duel.
    /// </summary>
    private static Dictionary<int, MatchParticipant?> BuildOpponentMap(
        List<MatchParticipant> participants)
    {
        var map = new Dictionary<int, MatchParticipant?>(participants.Count);
        foreach (var p in participants)
        {
            if (string.IsNullOrEmpty(p.TeamPosition))
            {
                map[p.ParticipantId] = null;
                continue;
            }

            MatchParticipant? found = null;
            var ambiguous = false;
            foreach (var o in participants)
            {
                if (o.TeamId == p.TeamId || o.TeamPosition != p.TeamPosition)
                {
                    continue;
                }

                if (found is not null)
                {
                    ambiguous = true;
                    break;
                }

                found = o;
            }

            map[p.ParticipantId] = ambiguous ? null : found;
        }

        return map;
    }

    /// <summary>
    /// The @15 point of the lead curve, for <c>laning15</c>. Null when that mark is not covered on
    /// both sides, even if others are.
    /// </summary>
    private static MatchDetailLaning15ReadModel? Laning15Of(IReadOnlyList<LaneLead> leads)
    {
        foreach (var lead in leads)
        {
            if (lead.Minute == LaningIntervalMinute)
            {
                return new MatchDetailLaning15ReadModel
                {
                    CsDiff = lead.CsDiff,
                    GoldDiff = lead.GoldDiff,
                    XpDiff = lead.XpDiff,
                };
            }
        }

        return null;
    }

    /// <summary>
    /// True when <paramref name="self"/> reached level 2 strictly before their lane opponent. Null
    /// with no opponent or fewer than two skill events on either side.
    /// </summary>
    private static bool? ComputeFirstToLevelTwo(
        MatchParticipant self,
        MatchParticipant? opponent)
    {
        if (opponent is null)
        {
            return null;
        }

        var selfLevel2 = LevelTwoTimestamp(self);
        var foeLevel2 = LevelTwoTimestamp(opponent);
        if (selfLevel2 is null || foeLevel2 is null)
        {
            return null;
        }

        return selfLevel2.Value < foeLevel2.Value;
    }

    private static int? LevelTwoTimestamp(MatchParticipant p)
    {
        // The second skill-up is level 2; sorted by timestamp to be safe.
        var ordered = p.SkillEvents
            .OrderBy(e => e.TimestampMs)
            .ToList();
        return ordered.Count >= 2 ? ordered[1].TimestampMs : null;
    }

    /// <summary>One rune selection row: owning style, slot index and perk id.</summary>
    internal sealed record PerkRow(int ParticipantId, int StyleId, int SelectionIndex, int PerkId);
}
