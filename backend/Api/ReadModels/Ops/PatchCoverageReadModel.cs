namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Whether the patches the public surfaces read are servable, and if not, whether nothing has
/// aggregated them yet or they genuinely have too few games. Those call for opposite reactions,
/// so they are separate verdicts.
/// </summary>
public sealed record PatchCoverageReadModel
{
    /// <summary>The ranked queue every count here is scoped to (<c>MainAnalysis:QueueId</c>).</summary>
    public int QueueId { get; init; }

    /// <summary>
    /// The games floor the public reads apply, echoed from <c>ChampionsList:MinSampleGames</c> so
    /// this page never judges against a bar the site does not enforce.
    /// </summary>
    public int MinSampleGames { get; init; }

    /// <summary>The floor stated in words, so the verdict never rests on a bare number.</summary>
    public string FloorNote { get; init; } = string.Empty;

    /// <summary>
    /// The patch the patch-less public reads serve today, as the champion directory resolves it: the
    /// newest one clearing <c>ChampionsList:MinServablePatchLines</c>, so possibly older than the newest
    /// aggregated one. Null when nothing has been aggregated.
    /// </summary>
    public string? CurrentPatch { get; init; }

    /// <summary>
    /// The current patch's verdict, hoisted so the page opens on the answer.
    /// See <see cref="PatchCoverageRowReadModel.Verdict"/>.
    /// </summary>
    public PatchVerdict Verdict { get; init; }

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c> for the current patch.</summary>
    public DetectorStatus Status { get; init; }

    /// <summary>The current patch's verdict in a sentence, with the floor in it.</summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>
    /// Why no verdict could be given, when a measurement the page rests on failed. Without the
    /// coverage rollup, "thin" and "not aggregated" are indistinguishable, and guessing is worse
    /// than saying nothing.
    /// </summary>
    public string? UnknownReason { get; init; }

    /// <summary>Covered patches, newest first.</summary>
    public IReadOnlyList<PatchCoverageRowReadModel> Patches { get; init; } = [];

    /// <summary>
    /// How the participant figures are obtained (derived from the match count, not counted), stated
    /// beside them. Null when no patch was measured.
    /// </summary>
    public string? ParticipantsNote { get; init; }

    /// <summary>Which tables were read and what that costs.</summary>
    public string SourceNote { get; init; } = string.Empty;

    /// <summary>When the view was computed. Every age on it is relative to this, not to the browser's clock.</summary>
    public DateTime EvaluatedAtUtc { get; init; }
}

/// <summary>One patch's ingestion, aggregate coverage and per-fold state.</summary>
public sealed record PatchCoverageRowReadModel
{
    /// <summary>Normalised "MAJOR.MINOR" patch.</summary>
    public string Patch { get; init; } = string.Empty;

    /// <summary>True for the patch the public reads currently resolve to.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>
    /// First-match-wins verdict:
    /// <list type="bullet">
    ///   <item><c>servable</c>: enough lines clear the floor for the patch-scoped surfaces to mean something;</item>
    ///   <item><c>notAggregated</c>: matches were ingested but no aggregate row exists yet (wait, or check the fold);</item>
    ///   <item><c>thin</c>: aggregated, and still short of the bar (the patch lacks games);</item>
    ///   <item><c>unknown</c>: nothing ingested and nothing aggregated.</item>
    /// </list>
    /// </summary>
    public PatchVerdict Verdict { get; init; }

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c>.</summary>
    public DetectorStatus Status { get; init; }

    /// <summary>The verdict in a sentence, naming the floor and the bar it was judged against.</summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>Matches ingested on this patch, on the scoped queue.</summary>
    public long Matches { get; init; }

    /// <summary>
    /// The match count times the queue's roster size, derived rather than counted; see
    /// <see cref="PatchCoverageReadModel.ParticipantsNote"/>.
    /// </summary>
    public long Participants { get; init; }

    /// <summary>Earliest game start on the patch, or null when no match survives retention.</summary>
    public DateTime? FirstGameStartUtc { get; init; }

    /// <summary>Latest game start on the patch.</summary>
    public DateTime? LastGameStartUtc { get; init; }

    /// <summary>Matches and participants by game date (UTC), oldest first.</summary>
    public IReadOnlyList<PatchCoverageDayReadModel> Daily { get; init; } = [];

    /// <summary>
    /// <c>(champion, lane)</c> pairs holding at least one aggregate row on this patch, at the grain
    /// and queue filter the champion directory groups by, lane-less rows excluded.
    /// </summary>
    public long Lines { get; init; }

    /// <summary>Of those, the ones whose summed games reach <see cref="PatchCoverageReadModel.MinSampleGames"/>.</summary>
    public long LinesPastFloor { get; init; }

    /// <summary>Distinct champions with at least one line on this patch.</summary>
    public long Champions { get; init; }

    /// <summary>Distinct champions with at least one line past the floor.</summary>
    public long ChampionsPastFloor { get; init; }

    /// <summary>
    /// The bar <see cref="LinesPastFloor"/> was judged against, or null when the patch was
    /// not judged. Derived from the median of the comparable patches, or from
    /// <c>PatchCoverage:ServableLinesMinimum</c> when there is no comparable patch.
    /// </summary>
    public double? ServableLinesBar { get; init; }

    /// <summary>Where that bar came from, in words.</summary>
    public string? ServableLinesBarNote { get; init; }

    /// <summary>
    /// Below-floor lines on their champion's primary lane of this patch, which
    /// <see cref="BelowFloor"/> is drawn from. The off-role tail is left out: it lacks games because
    /// nobody plays the champion there, not because the patch lacks matches. It is
    /// <see cref="Lines"/> minus <see cref="LinesPastFloor"/> minus this.
    /// </summary>
    public long BelowFloorCount { get; init; }

    /// <summary>
    /// Those lines, closest to the floor first, capped by <c>PatchCoverage:ThinLineLimit</c>: the
    /// lines about to clear say how far off a thin patch is.
    /// </summary>
    public IReadOnlyList<PatchThinLineReadModel> BelowFloor { get; init; } = [];

    /// <summary>Per-fold coverage and freshness on this patch.</summary>
    public IReadOnlyList<PatchFoldCoverageReadModel> Folds { get; init; } = [];
}

/// <summary>One game date's ingestion on a patch.</summary>
public sealed record PatchCoverageDayReadModel
{
    /// <summary>Game date in UTC, ISO "yyyy-MM-dd".</summary>
    public string Date { get; init; } = string.Empty;

    public long Matches { get; init; }

    public long Participants { get; init; }
}

/// <summary>A <c>(champion, lane)</c> line that has games but not enough of them.</summary>
public sealed record PatchThinLineReadModel
{
    /// <summary>Riot champion id (the admin resolves names from static data).</summary>
    public int ChampionId { get; init; }

    /// <summary>Lane the line is scoped to (TOP/JUNGLE/MIDDLE/BOTTOM/UTILITY).</summary>
    public string Position { get; init; } = string.Empty;

    /// <summary>Games summed across the patch's scope rows for this line.</summary>
    public long Games { get; init; }

    /// <summary>Games still missing before the line clears the floor.</summary>
    public long GamesToFloor { get; init; }
}

/// <summary>
/// One aggregation fold's state on one patch: how much it has produced, how fresh that is, and,
/// for folds that cannot be backfilled, whether the patch is in scope for it.
/// </summary>
public sealed record PatchFoldCoverageReadModel
{
    /// <summary>Stable key (<c>builds</c>, <c>matchups</c>, <c>bans</c>, …).</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Human label for the fold.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>
    /// False when this patch predates the fold. Raw match payloads are not kept, so a fold that
    /// shipped mid-corpus can never be backfilled; a zero would read as a broken fold, so every
    /// count on such a row is null and <see cref="NotMeasuredNote"/> says why.
    /// </summary>
    public bool Measured { get; init; } = true;

    /// <summary>The oldest patch the fold has any row on, or null when it has none at all.</summary>
    public string? FirstMeasuredPatch { get; init; }

    /// <summary>Set if and only if <see cref="Measured"/> is false: "not measured before &lt;patch&gt;".</summary>
    public string? NotMeasuredNote { get; init; }

    /// <summary>Aggregate rows on this patch, or null when the patch is out of the fold's scope.</summary>
    public long? Rows { get; init; }

    /// <summary>Distinct champions on this patch, or null when out of scope.</summary>
    public long? Champions { get; init; }

    /// <summary>Newest write on this patch, or null when there is none.</summary>
    public DateTime? LastAggregatedAtUtc { get; init; }

    /// <summary>Hours since that write, judged against <c>DataQualityDetectors:AggregationStale*Hours</c>.</summary>
    public double? AgeHours { get; init; }

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c> for that age.</summary>
    public DetectorStatus Status { get; init; }

    /// <summary>
    /// Matches on this patch the fold has not folded yet, from its per-match flag. Null for folds
    /// with no such flag (builds and mains replace by scope per account).
    /// </summary>
    public long? PendingMatches { get; init; }

    /// <summary>What this fold feeds and how to read its numbers.</summary>
    public string? Note { get; init; }
}
