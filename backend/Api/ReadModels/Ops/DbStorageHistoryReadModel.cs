namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Storage growth over a window, plus the disk-exhaustion forecast. Read entirely from the
/// daily snapshot collection, so the page never runs a <c>pg_catalog</c> scan of its own.
/// </summary>
public sealed record DbStorageHistoryReadModel
{
    /// <summary>Days covered, oldest first. Empty until the snapshot step has run.</summary>
    public IReadOnlyList<DbStorageDailyPoint> Daily { get; init; } = [];

    /// <summary>
    /// The largest tables, each with its own series, capped by <c>StorageHistory:TopTables</c>;
    /// smaller tables still count towards <see cref="DbStorageDailyPoint.TotalBytes"/>.
    /// </summary>
    public IReadOnlyList<DbStorageTableSeries> Tables { get; init; } = [];

    /// <summary>
    /// The storage engines the window holds readings for: <c>postgres</c>, <c>mongo</c>, or both.
    /// Where Mongo is unconfigured the totals cover Postgres only, and the panel says so.
    /// </summary>
    public IReadOnlyList<string> Engines { get; init; } = [];

    /// <summary>
    /// How many of the most recent days the forecast may fit: the trailing run of days measuring
    /// the same engines as the latest one. An engine appearing adds its footprint in one step,
    /// and a step is not a growth rate. Exposed so the panel names the reason a forecast is
    /// missing rather than re-deriving the rule.
    /// </summary>
    public int ComparableDays { get; init; }

    /// <summary>
    /// Null when no honest projection can be made (too little history, flat or shrinking storage,
    /// or no configured disk capacity); <see cref="ForecastAbsence"/> says which.
    /// </summary>
    public DbStorageForecast? Forecast { get; init; }

    /// <summary>Why <see cref="Forecast"/> is null; null when there is one.</summary>
    public DbStorageForecastAbsence? ForecastAbsence { get; init; }

    /// <summary>How many comparable days a forecast needs.</summary>
    public int ForecastMinimumDays { get; init; }
}

/// <summary>One day's totals across the whole database.</summary>
public sealed record DbStorageDailyPoint
{
    public DateTime DateUtc { get; init; }

    /// <summary>
    /// What occupies the volume that day: measured <c>pg_database_size</c> (catalogs included)
    /// plus Mongo's on-disk size, summed because both engines share one volume. This, not
    /// <see cref="TotalBytes"/>, is what the forecast projects.
    /// </summary>
    public long DatabaseBytes { get; init; }

    /// <summary>
    /// The Postgres half of <see cref="DatabaseBytes"/>; 0 when the day has no Postgres reading.
    /// </summary>
    public long PostgresBytes { get; init; }

    /// <summary>
    /// The Mongo half of <see cref="DatabaseBytes"/>; 0 on days Mongo was not measured, which is
    /// why the forecast only fits days measuring the same engines as the latest one.
    /// </summary>
    public long MongoBytes { get; init; }

    /// <summary>
    /// Sum of the per-object sizes: <c>pg_total_relation_size</c> over
    /// <c>public</c>-schema tables, plus each Mongo collection's storage + indexes.
    /// </summary>
    public long TotalBytes { get; init; }

    /// <summary>Sum of the planner's live-tuple estimates. A trend figure, not an audit count.</summary>
    public long RowEstimate { get; init; }
}

/// <summary>One table's growth over the window.</summary>
public sealed record DbStorageTableSeries
{
    /// <summary>Which engine owns the object: <c>postgres</c> or <c>mongo</c>.</summary>
    public string Engine { get; init; } = string.Empty;

    public string TableName { get; init; } = string.Empty;

    public IReadOnlyList<DbStorageTablePoint> Points { get; init; } = [];

    /// <summary>Most recent measured size.</summary>
    public long CurrentBytes { get; init; }

    /// <summary>
    /// Average bytes added per day across the window (first to last observation,
    /// divided by the days between them). Negative when the table shrank.
    /// </summary>
    public long BytesPerDay { get; init; }

    /// <summary>Average rows added per day, on the same first-to-last basis.</summary>
    public long RowsPerDay { get; init; }

    /// <summary>
    /// Growth over the window as a fraction of the starting size (0.25 = +25%). Null when the
    /// table started at zero bytes: undefined rather than infinite.
    /// </summary>
    public double? GrowthRate { get; init; }
}

/// <summary>One table's size on one day.</summary>
public sealed record DbStorageTablePoint
{
    public DateTime DateUtc { get; init; }

    public long TotalBytes { get; init; }

    public long RowEstimate { get; init; }
}

/// <summary>The fitted growth rate and when it reaches each configured fill level.</summary>
public sealed record DbStorageForecast
{
    /// <summary>Least-squares slope of database size against time, in bytes per day.</summary>
    public long BytesPerDay { get; init; }

    /// <summary>The configured volume size the thresholds are percentages of.</summary>
    public long DiskCapacityBytes { get; init; }

    public IReadOnlyList<DbStorageThresholdCrossing> Crossings { get; init; } = [];
}

/// <summary>When the fitted line reaches one fill level.</summary>
public sealed record DbStorageThresholdCrossing
{
    /// <summary>Fill level as a percentage of the disk (80, 90, 100…).</summary>
    public double Percent { get; init; }

    public long ThresholdBytes { get; init; }

    /// <summary>
    /// Projected crossing date. Null when it lands more than a century away in either direction.
    /// A date in the past means the level is already breached.
    /// </summary>
    public DateTime? ProjectedAtUtc { get; init; }
}

/// <summary>Why the storage history carries no forecast.</summary>
public enum DbStorageForecastAbsence
{
    /// <summary>No snapshot recorded yet: the ingestor writes one per pipeline run.</summary>
    NoSnapshots,

    /// <summary>The measured engines changed within the minimum window: the trend restarts after the step.</summary>
    EnginesChanged,

    /// <summary>Fewer days of history than a trend needs.</summary>
    TooFewDays,

    /// <summary>No disk capacity (or no threshold) is configured to forecast against.</summary>
    NoCapacityConfigured,

    /// <summary>Storage is flat or shrinking over the window.</summary>
    NotGrowing
}
