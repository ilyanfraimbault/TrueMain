using Core.Lol.Performance;
using Data.Entities;

namespace TrueMain.Services.Truemains.PlayerChampions;

/// <summary>One participant's timeline snapshot at a canonical minute mark.</summary>
/// <param name="ParticipantId">The participant the snapshot belongs to.</param>
/// <param name="Minute">Canonical mark (5, 10, 15, 20, 30).</param>
/// <param name="Cs">Lane minions + neutral monsters at that mark.</param>
/// <param name="Gold">Total gold at that mark.</param>
/// <param name="Xp">Experience at that mark.</param>
public readonly record struct TimelineMark(int ParticipantId, int Minute, int Cs, int Gold, int Xp);

/// <summary>
/// The end-of-game half of one participant's scoring inputs, in the shape every
/// surface can project its own row type into.
/// </summary>
/// <param name="ParticipantId">Riot participant id within the match (1..10).</param>
/// <param name="TeamId">100 = blue side, 200 = red side.</param>
/// <param name="TeamPosition">Riot team position; null or empty when unassigned.</param>
/// <param name="Win">Whether this participant's side won.</param>
/// <param name="Kills">Champion kills.</param>
/// <param name="Deaths">Deaths.</param>
/// <param name="Assists">Assists.</param>
/// <param name="Cs">Lane minions + neutral monsters.</param>
/// <param name="DamageToChampions">Total damage dealt to champions.</param>
/// <param name="GoldEarned">Total gold earned.</param>
/// <param name="VisionScore">End-of-game vision score.</param>
public readonly record struct ScoredParticipant(
    int ParticipantId,
    int TeamId,
    string? TeamPosition,
    bool Win,
    int Kills,
    int Deaths,
    int Assists,
    int Cs,
    int DamageToChampions,
    int GoldEarned,
    int VisionScore);

/// <summary>
/// Turns the timeline rows the read paths already load into the timeline input of
/// <see cref="PerformanceScore"/>: the per-mark leads over the lane opponent. Shared by every
/// surface that scores a match, so a row that says MVP cannot disagree with its detail panel.
/// </summary>
public static class PerformanceInputs
{
    /// <summary>Shared empty mark set for a match with no timeline coverage.</summary>
    public static readonly IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> NoMarks
        = new Dictionary<(int ParticipantId, int Minute), TimelineMark>();

    /// <summary>
    /// The scoring input of every participant of one match: side totals for the share components and
    /// the lane opponent's marks for the lead components.
    /// </summary>
    /// <param name="participants">Every participant of the match.</param>
    /// <param name="durationSeconds">Game length in seconds; 0 disables the per-minute components.</param>
    /// <param name="marks">The match's timeline marks, keyed by (participant, minute).</param>
    public static IReadOnlyList<(ScoredParticipant Participant, PerformanceScoreInput Input)> BuildMatchInputs(
        IReadOnlyList<ScoredParticipant> participants,
        int durationSeconds,
        IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> marks)
    {
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(marks);

        var teamKills = new Dictionary<int, int>();
        var teamDamage = new Dictionary<int, int>();
        var teamGold = new Dictionary<int, int>();
        foreach (var p in participants)
        {
            teamKills[p.TeamId] = teamKills.GetValueOrDefault(p.TeamId) + p.Kills;
            teamDamage[p.TeamId] = teamDamage.GetValueOrDefault(p.TeamId) + p.DamageToChampions;
            teamGold[p.TeamId] = teamGold.GetValueOrDefault(p.TeamId) + p.GoldEarned;
        }

        var durationMinutes = durationSeconds > 0 ? durationSeconds / 60d : 0d;

        var built = new List<(ScoredParticipant, PerformanceScoreInput)>(participants.Count);
        foreach (var p in participants)
        {
            built.Add((p, new PerformanceScoreInput
            {
                TeamPosition = p.TeamPosition ?? string.Empty,
                Kills = p.Kills,
                Deaths = p.Deaths,
                Assists = p.Assists,
                TeamKills = teamKills.GetValueOrDefault(p.TeamId),
                DamageToChampions = p.DamageToChampions,
                TeamDamageToChampions = teamDamage.GetValueOrDefault(p.TeamId),
                GoldEarned = p.GoldEarned,
                TeamGoldEarned = teamGold.GetValueOrDefault(p.TeamId),
                Cs = p.Cs,
                VisionScore = p.VisionScore,
                GameDurationMinutes = durationMinutes,
                LaneLeads = BuildLaneLeads(p.ParticipantId, FindLaneOpponent(participants, p), marks),
            }));
        }

        return built;
    }

    /// <summary>
    /// The lane opponent of <paramref name="self"/>: the other side's participant on the same
    /// non-empty position, only when there is exactly one; null otherwise.
    /// </summary>
    /// <remarks>
    /// "Exactly one" is enforced: taking the first would compare the player against a row chosen by
    /// Postgres' row order. No opponent drops the lead components, which the model handles.
    /// </remarks>
    /// <param name="participants">Every participant of the match.</param>
    /// <param name="self">The participant whose opponent is being resolved.</param>
    public static int? FindLaneOpponent(
        IReadOnlyList<ScoredParticipant> participants,
        ScoredParticipant self)
    {
        ArgumentNullException.ThrowIfNull(participants);

        if (string.IsNullOrEmpty(self.TeamPosition))
        {
            return null;
        }

        int? found = null;
        foreach (var other in participants)
        {
            if (other.TeamId == self.TeamId || other.TeamPosition != self.TeamPosition)
            {
                continue;
            }

            if (found is not null)
            {
                // Two candidates: no lane opponent rather than a coin-flip one.
                return null;
            }

            found = other.ParticipantId;
        }

        return found;
    }

    /// <summary>
    /// Leads over the lane opponent at every mark both sides have a snapshot for. Empty with no
    /// opponent or no shared mark, which drops the laning and mid-game components rather than scoring
    /// them 0. Iterates <see cref="TimelineSnapshotMarks.Minutes"/>, so the leads stay sorted and
    /// bounded even if an off-grid mark is ever stored.
    /// </summary>
    public static IReadOnlyList<LaneLead> BuildLaneLeads(
        int participantId,
        int? opponentParticipantId,
        IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);

        if (opponentParticipantId is not { } opponentId)
        {
            return Array.Empty<LaneLead>();
        }

        var leads = new List<LaneLead>();
        foreach (var minute in TimelineSnapshotMarks.Minutes)
        {
            if (!marks.TryGetValue((participantId, minute), out var self)
                || !marks.TryGetValue((opponentId, minute), out var foe))
            {
                continue;
            }

            leads.Add(new LaneLead(
                minute,
                self.Gold - foe.Gold,
                self.Cs - foe.Cs,
                self.Xp - foe.Xp));
        }

        return leads;
    }
}
