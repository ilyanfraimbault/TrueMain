namespace Data.Entities;

public class Match
{
    // Immutable identity-wise once created (only the ingest/aggregate flags below are ever flipped),
    // so the id and platform are required + init.
    public required string Id { get; init; }

    public required string PlatformId { get; init; }

    public int QueueId { get; set; }

    public int MapId { get; set; }

    public string GameMode { get; set; } = string.Empty;

    public string GameType { get; set; } = string.Empty;

    public DateTime GameStartTimeUtc { get; set; }

    public int GameDurationSeconds { get; set; }

    public string GameVersion { get; set; } = string.Empty;

    /// <summary>
    /// Riot's <c>info.gameCreation</c>: when the lobby was created, earlier than
    /// <see cref="GameStartTimeUtc"/>. Null on older matches.
    /// </summary>
    public DateTime? GameCreationUtc { get; set; }

    /// <summary>Riot's <c>info.gameEndTimestamp</c>. Null on older matches and on a payload that omits it.</summary>
    public DateTime? GameEndTimestampUtc { get; set; }

    /// <summary>
    /// Riot's <c>info.endOfGameResult</c>, verbatim. Ingestion refuses any value other than
    /// <c>GameComplete</c> (an <c>Abort_*</c> shell is not a game), so a stored row holds
    /// <c>GameComplete</c> or null (an older match or payload).
    /// </summary>
    public string? EndOfGameResult { get; set; }

    /// <summary>
    /// Riot's <c>gameEndedInEarlySurrender</c> (the remake vote), lifted to the match since Riot
    /// repeats one value on all ten participants. One of the two remake signals
    /// <c>Data.Aggregation.ChampionCohort.IsRemake</c> composes, beside the duration floor that alone
    /// judges older matches, where it is false.
    /// </summary>
    public bool EndedInEarlySurrender { get; set; }

    /// <summary>
    /// The canonical <c>major.minor</c> patch of <see cref="GameVersion"/>, a stored generated column
    /// so it can be indexed: narrowing the full version with <c>LIKE '16.17.%'</c> cannot use an index.
    /// </summary>
    /// <remarks>
    /// The generating expression mirrors <c>Core.Lol.Patches.PatchVersion.TryParse</c> followed by
    /// <c>ToMajorMinor()</c>: the first two dot-separated, trimmed, non-empty segments, each re-rendered
    /// as an integer ("16.04.5" → "16.4"), and null whenever that parse fails. Never assigned from code:
    /// Postgres computes it on write, EF maps it read-only.
    /// </remarks>
    public string? Patch { get; private set; }

    public DateTime CreatedAtUtc { get; set; }

    public bool TimelineIngested { get; set; }

    /// <summary>
    /// Set once this match's timeline snapshots are pruned down to the canonical marks
    /// (5/10/15/20/30), so retention never re-scans a pruned match. Ingest sets it with
    /// <see cref="TimelineIngested"/>: it only ever writes the marks.
    /// </summary>
    public bool TimelineSnapshotsPruned { get; set; }

    /// <summary>
    /// Set once this match has been folded into <see cref="ChampionMatchupStat"/> (game counters and
    /// the 15-minute lane verdict in the same pass), so each match is aggregated exactly once. One flag
    /// for both halves: two flags let a match fold its halves into two rows when its elo bracket was
    /// stamped in between. Dies with the match on retention, so an aged-out patch's rows freeze.
    /// </summary>
    public bool MatchupLeadAggregated { get; set; }

    /// <summary>
    /// Set once this match has been folded into the champion synergy aggregates, the same
    /// one-fold-per-match gate as <see cref="MatchupLeadAggregated"/>. Not backfilled to true: the
    /// synergy tables started empty, so every retained match had to be folded once. A new incremental
    /// flag is backfilled to true only when a full recompute already populated its aggregate.
    /// </summary>
    public bool SynergyAggregated { get; set; }

    /// <summary>
    /// Set once this match has been folded into the opposing-pair aggregates. The pair pass folds both
    /// pair aggregates of a match together and sets this with <see cref="SynergyAggregated"/>; the two
    /// may differ only on matches one side folded before the passes were merged, which is why both
    /// remain until #2840 drops this one.
    /// </summary>
    public bool OpponentAggregated { get; set; }

    /// <summary>
    /// Set once this match has been folded into <c>champion_scaling_stats</c>, the same gate as
    /// <see cref="SynergyAggregated"/>.
    /// </summary>
    public bool ScalingAggregated { get; set; }

    /// <summary>
    /// Set once this match has been folded into the champion ban aggregates, the same gate as
    /// <see cref="SynergyAggregated"/>. Backfilled to true for matches stored before bans were: those
    /// have no <see cref="MatchBan"/> rows, and folding them would add to the ban denominator without
    /// adding bans, deflating every champion's rate.
    /// </summary>
    public bool BansAggregated { get; set; }

    /// <summary>
    /// Whether this match has been folded into <c>champion_profile_stats</c>, the same gate as
    /// <see cref="SynergyAggregated"/>. A match whose participants carry no context fields simply
    /// contributes nothing when folded.
    /// </summary>
    public bool ProfileAggregated { get; set; }

    /// <summary>
    /// Whether this match has been folded into the situational item context, the same gate as
    /// <see cref="ProfileAggregated"/>. A match whose participants carry no context still folds: the
    /// axes come from the other participants' profiles, not from this match's own columns.
    /// </summary>
    public bool ItemContextAggregated { get; set; }

    /// <summary>
    /// Whether this match's timeline has been folded into <c>pace_benchmark_stats</c>. The fold reads the
    /// timeline in memory while ingesting it, so it has no backlog: a match ingested before is never
    /// folded. The flag is flipped by a conditional update in the fold's transaction, so two accounts
    /// ingesting the same match cannot both count it.
    /// </summary>
    public bool PaceBenchmarkAggregated { get; set; }

    /// <summary>
    /// Whether this match's participants are reflected in the champion pattern aggregates
    /// (<c>champion_aggregate_scopes</c> / <c>_patterns</c>). Not a fold-once gate: the pattern
    /// aggregates are replace-by-slice, one (account, champion, patch, platform) slice at a time, so a
    /// match whose participants changed is set back to false and its slices rebuilt on the next run.
    /// The writers that change what the aggregation reads off a participant row (the rank stamp, the
    /// lane fix, the role-bound slot) clear it through <c>PatternAggregationInvalidation</c>.
    /// </summary>
    public bool PatternAggregated { get; set; }

    public ICollection<MatchParticipant> Participants { get; set; } = new List<MatchParticipant>();
}
