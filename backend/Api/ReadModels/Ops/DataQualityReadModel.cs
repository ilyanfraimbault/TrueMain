using System.Text.Json.Serialization;

namespace TrueMain.ReadModels.Ops;

/// <summary>
/// The data-quality checks the panel can run, each independently listable. The
/// camelCase name is what crosses the API boundary and what the <c>issue</c> query filter accepts.
/// </summary>
public enum DataQualityIssueType
{
    /// <summary>
    /// <c>Match.TimelineIngested = false</c> for longer than the staleness window: the timeline
    /// backfill looks stuck rather than pending. Queue-agnostic.
    /// </summary>
    [JsonStringEnumMemberName("missingTimeline")]
    MissingTimeline,

    /// <summary>
    /// The number of <c>match_participants</c> rows differs from the queue's
    /// expected participant count. Only for queues with a known profile.
    /// </summary>
    [JsonStringEnumMemberName("wrongParticipantCount")]
    WrongParticipantCount,

    /// <summary>
    /// A team is missing one of the five Summoner's Rift lane positions. Only
    /// for lane-based queues (SR 5v5); never fires on ARAM/Arena.
    /// </summary>
    [JsonStringEnumMemberName("missingTeamPosition")]
    MissingTeamPosition,

    /// <summary>
    /// <c>GameDurationSeconds</c> is 0, almost always a remake or ingest glitch. Queue-agnostic.
    /// </summary>
    [JsonStringEnumMemberName("zeroDuration")]
    ZeroDuration,

    /// <summary>
    /// The same champion appears twice on one team: a duplicated or garbled participant row. Only
    /// for lane-based queues.
    /// </summary>
    [JsonStringEnumMemberName("duplicateChampion")]
    DuplicateChampion
}

/// <summary>
/// A page of flagged matches, grouped by issue type: a capped sample per issue plus the full
/// count. <see cref="Total"/> counts distinct flagged matches across the active filters.
/// </summary>
public sealed record IncompleteMatchesReadModel
{
    public IReadOnlyList<DataQualityIssueGroupReadModel> Groups { get; init; } = [];

    /// <summary>Distinct matches flagged by at least one active check.</summary>
    public long Total { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }

    /// <summary>
    /// Matches with <c>TimelineIngested = false</c> are only flagged once older than this many
    /// hours, so the normal recovery backlog is not reported as stuck.
    /// </summary>
    public int StaleTimelineThresholdHours { get; init; }
}

/// <summary>How many matches each check flags, without the rows.</summary>
public sealed record IncompleteMatchCountsReadModel
{
    /// <summary>One entry per check that flags at least one match, in declaration order.</summary>
    public IReadOnlyList<IncompleteMatchCountReadModel> Counts { get; init; } = [];

    /// <summary>Distinct matches flagged by at least one check in scope.</summary>
    public long Total { get; init; }

    /// <inheritdoc cref="IncompleteMatchesReadModel.StaleTimelineThresholdHours"/>
    public int StaleTimelineThresholdHours { get; init; }
}

public sealed record IncompleteMatchCountReadModel
{
    public DataQualityIssueType IssueType { get; init; }

    public int Count { get; init; }
}

/// <summary>One issue type's flagged matches: a capped sample plus the full count.</summary>
public sealed record DataQualityIssueGroupReadModel
{
    /// <summary>The <see cref="DataQualityIssueType"/> name (camelCase on the wire).</summary>
    public DataQualityIssueType IssueType { get; init; }

    /// <summary>Total matches flagged by this check across the active filters.</summary>
    public long Count { get; init; }

    /// <summary>Newest-first sample of flagged matches (bounded by the page size).</summary>
    public IReadOnlyList<FlaggedMatchReadModel> Matches { get; init; } = [];
}

/// <summary>A single flagged match row in the list.</summary>
public sealed record FlaggedMatchReadModel
{
    public string MatchId { get; init; } = string.Empty;

    public string PlatformId { get; init; } = string.Empty;

    public int QueueId { get; init; }

    public DateTime GameStartTimeUtc { get; init; }

    public int GameDurationSeconds { get; init; }

    public bool TimelineIngested { get; init; }

    /// <summary>Actual <c>match_participants</c> row count for this match.</summary>
    public int ParticipantCount { get; init; }

    /// <summary>Expected participant count for the queue, or null if the queue is unknown.</summary>
    public int? ExpectedParticipantCount { get; init; }

    /// <summary>
    /// Every issue this match is flagged by (a match can trip several checks),
    /// as <see cref="DataQualityIssueType"/> names.
    /// </summary>
    public IReadOnlyList<DataQualityIssueType> Issues { get; init; } = [];
}

/// <summary>
/// Per-match detail: both teams laid out by position with the gaps identified.
/// Returned by <c>GET /ops/data-quality/match/{id}</c>.
/// </summary>
public sealed record MatchDataQualityDetailReadModel
{
    public string MatchId { get; init; } = string.Empty;

    public string PlatformId { get; init; } = string.Empty;

    public int QueueId { get; init; }

    public string GameMode { get; init; } = string.Empty;

    public DateTime GameStartTimeUtc { get; init; }

    public int GameDurationSeconds { get; init; }

    public string GameVersion { get; init; } = string.Empty;

    public bool TimelineIngested { get; init; }

    public int ParticipantCount { get; init; }

    public int? ExpectedParticipantCount { get; init; }

    /// <summary>True when the queue has a known profile (count/position rules apply).</summary>
    public bool QueueKnown { get; init; }

    /// <summary>True when <c>TeamPosition</c> is meaningful for this queue.</summary>
    public bool HasLanes { get; init; }

    /// <summary>Issue types this match is flagged by, as <see cref="DataQualityIssueType"/> names.</summary>
    public IReadOnlyList<DataQualityIssueType> Issues { get; init; } = [];

    /// <summary>
    /// One entry per team. For lane queues each team is laid out across the five
    /// canonical positions (missing slots flagged); for laneless queues the slots
    /// are the raw participants in roster order.
    /// </summary>
    public IReadOnlyList<MatchTeamReadModel> Teams { get; init; } = [];
}

/// <summary>One team's roster, laid out by position with gaps highlighted.</summary>
public sealed record MatchTeamReadModel
{
    /// <summary>Riot team id (100/200), or a synthetic index for non-standard splits.</summary>
    public int TeamId { get; init; }

    /// <summary>Actual participant rows ingested for this team.</summary>
    public int PlayerCount { get; init; }

    /// <summary>
    /// Players a complete team should carry for this queue, or null when the queue has no profile
    /// or the team id is non-standard. The slot list cannot say this, since it also holds lane gaps
    /// and unplaced members.
    /// </summary>
    public int? ExpectedPlayerCount { get; init; }

    /// <summary>
    /// Members whose <c>TeamPosition</c> mapped onto no canonical lane, appended after the lane
    /// slots. They exist, so the UI reports them as unplaced, not missing. Always 0 for laneless queues.
    /// </summary>
    public int UnplacedCount { get; init; }

    /// <summary>Team result, or null when the team has no ingested rows.</summary>
    public bool? Win { get; init; }

    public IReadOnlyList<MatchSlotReadModel> Slots { get; init; } = [];
}

/// <summary>
/// One position slot on a team. For lane queues, <see cref="Position"/> is one of
/// the five canonical lanes and <see cref="Filled"/> is false when no participant
/// occupies it. For laneless queues, <see cref="Position"/> is empty and every
/// slot is filled (one per participant).
/// </summary>
public sealed record MatchSlotReadModel
{
    /// <summary>Canonical lane name for lane queues; empty for laneless queues.</summary>
    public string Position { get; init; } = string.Empty;

    /// <summary>False when this lane slot has no participant (a gap to highlight).</summary>
    public bool Filled { get; init; }

    public int? ParticipantId { get; init; }

    public int? ChampionId { get; init; }

    public string? SummonerName { get; init; }

    public bool? Win { get; init; }

    /// <summary>
    /// True when this filled slot shares its champion with another slot on the
    /// same team (the duplicate-champion signal), so the UI can mark both.
    /// </summary>
    public bool DuplicateChampion { get; init; }
}
