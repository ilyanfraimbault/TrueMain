using System.Text.Json.Serialization;
namespace TrueMain.ReadModels.Ops;

/// <summary>
/// The automated anomaly detectors behind the admin data-quality panel: one card per detector,
/// each with its verdict, headline number and drill-down rows. The shape is uniform so the
/// panel renders any detector with one component. The prose lives here, next to the threshold
/// it explains, since this operator-only surface is English-only.
/// </summary>
public sealed record DataQualityDetectorsReadModel
{
    /// <summary>One entry per detector, in a stable presentation order.</summary>
    public IReadOnlyList<DataQualityDetectorReadModel> Detectors { get; init; } = [];

    /// <summary>
    /// When the detectors ran. Every age on the panel is relative to this, so a stale
    /// browser tab cannot silently age its own numbers.
    /// </summary>
    public DateTime EvaluatedAtUtc { get; init; }
}

/// <summary>One detector's card.</summary>
public sealed record DataQualityDetectorReadModel
{
    /// <summary>Stable camelCase key (e.g. <c>duplicateDimensionRows</c>).</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Short display title.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// <c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c>. Unknown means the detector could
    /// not compute its answer, never "measured and fine".
    /// </summary>
    public DetectorStatus Status { get; init; }

    /// <summary>
    /// The card's headline number, or null when unknown; <see cref="CountLabel"/> says what it counts.
    /// </summary>
    public long? Count { get; init; }

    /// <summary>What <see cref="Count"/> counts, as a noun phrase.</summary>
    public string CountLabel { get; init; } = string.Empty;

    /// <summary>One sentence answering "so what": the verdict in words, with the numbers in it.</summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>
    /// Why the answer is unknown. Set if and only if <see cref="Status"/> is <c>unknown</c>.
    /// </summary>
    public string? UnknownReason { get; init; }

    /// <summary>
    /// Which tables the detector reads and why that is affordable on a page view.
    /// </summary>
    public string SourceNote { get; init; } = string.Empty;

    /// <summary>The drill-down: one row per audited table / platform / family / patch.</summary>
    public IReadOnlyList<DataQualityDetectorRowReadModel> Rows { get; init; } = [];

    /// <summary>
    /// The configured levels this detector judged against, so the panel states the line it drew.
    /// </summary>
    public IReadOnlyList<DataQualityThresholdReadModel> Thresholds { get; init; } = [];

    /// <summary>
    /// True when a heavier, on-demand endpoint can expand this detector.
    /// </summary>
    public bool HasDrillDownEndpoint { get; init; }
}

/// <summary>
/// One drill-down row: a label, its own verdict, a number and a pre-formatted qualifier, generic
/// enough to need no per-detector payload shape.
/// </summary>
public sealed record DataQualityDetectorRowReadModel
{
    /// <summary>Table, platform, process, patch or check name.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c> for this row alone.</summary>
    public DetectorStatus Status { get; init; }

    /// <summary>The row's primary number, or null when it could not be measured.</summary>
    public double? Value { get; init; }

    /// <summary>
    /// The row's number as the panel prints it (with its unit), or null when unmeasured. Formatted
    /// here so the front end never branches on the detector.
    /// </summary>
    public string? ValueLabel { get; init; }

    /// <summary>
    /// The verdict of the measure <see cref="ValueLabel"/> prints, when it is not the row's own.
    /// A row can judge several measures and <see cref="Status"/> is the worst of them; painting the
    /// printed number with it would mislabel a fine reading. Null means the printed number is the
    /// judged one.
    /// </summary>
    public DetectorStatus? ValueStatus { get; init; }

    /// <summary>Why this row reads the way it does, or what it is measuring.</summary>
    public string? Note { get; init; }
}

/// <summary>One configured green/amber/red boundary, echoed for display.</summary>
public sealed record DataQualityThresholdReadModel
{
    /// <summary>What the levels apply to (e.g. "duplicate groups").</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Amber level, or null when disabled.</summary>
    public double? Amber { get; init; }

    /// <summary>Red level, or null when disabled.</summary>
    public double? Red { get; init; }

    /// <summary>Unit of the two levels.</summary>
    public DetectorThresholdUnit Unit { get; init; } = DetectorThresholdUnit.Count;

    /// <summary>
    /// Which side of the level is the bad one: <c>above</c> (a count, age or share that must stay
    /// low) or <c>below</c> (a floor). Without it a printed level is ambiguous.
    /// </summary>
    public DetectorThresholdDirection Direction { get; init; } = DetectorThresholdDirection.Above;
}

/// <summary>The unit a detector's levels are written in.</summary>
public enum DetectorThresholdUnit
{
    [JsonStringEnumMemberName("count")]
    Count,

    [JsonStringEnumMemberName("percent")]
    Percent,

    [JsonStringEnumMemberName("hours")]
    Hours,

    [JsonStringEnumMemberName("ratio")]
    Ratio,
}

/// <summary>Which side of a detector's level is the bad one.</summary>
public enum DetectorThresholdDirection
{
    [JsonStringEnumMemberName("above")]
    Above,

    [JsonStringEnumMemberName("below")]
    Below,
}

/// <summary>
/// The on-demand per-champion aggregate-freshness breakdown. Split off the detector payload
/// because it needs a grouped scan of <c>champion_aggregate_scopes</c>, affordable on a click
/// but not on every page view.
/// </summary>
public sealed record AggregateFreshnessReadModel
{
    /// <summary>Patches covered, newest first.</summary>
    public IReadOnlyList<string> Patches { get; init; } = [];

    /// <summary>
    /// Champions whose newest aggregate row is oldest first, capped by
    /// <c>DataQualityDetectors:FreshnessChampionLimit</c>.
    /// </summary>
    public IReadOnlyList<ChampionFreshnessRowReadModel> Champions { get; init; } = [];

    /// <summary>Distinct champions with at least one aggregate row in the covered patches.</summary>
    public int ChampionCount { get; init; }

    /// <summary>Champions whose newest row is older than the amber cadence.</summary>
    public int StaleChampionCount { get; init; }

    /// <summary>The amber cadence, in hours, this breakdown judged against.</summary>
    public double StaleAfterHours { get; init; }

    /// <summary>When the breakdown was computed.</summary>
    public DateTime EvaluatedAtUtc { get; init; }
}

/// <summary>One champion's aggregate freshness on a patch.</summary>
public sealed record ChampionFreshnessRowReadModel
{
    /// <summary>Riot champion id (the admin resolves names from static data).</summary>
    public int ChampionId { get; init; }

    /// <summary>Normalised "MAJOR.MINOR" patch.</summary>
    public string Patch { get; init; } = string.Empty;

    /// <summary>Newest <c>AggregatedAtUtc</c> across the champion's scope rows on that patch.</summary>
    public DateTime LastAggregatedAtUtc { get; init; }

    /// <summary>Hours since that refresh.</summary>
    public double AgeHours { get; init; }

    /// <summary>Scope rows behind the reading, so a one-account champion reads as thin rather than broken.</summary>
    public long ScopeRows { get; init; }

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> for this champion's age.</summary>
    public DetectorStatus Status { get; init; }
}
