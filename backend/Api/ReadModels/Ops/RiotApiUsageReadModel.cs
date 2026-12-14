namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Riot API usage over a relative window: totals, a per-endpoint breakdown, a status-code
/// histogram, a call-volume series, and the latest rate-limit header snapshot. Sourced from the
/// per-minute <c>riot_api_call_rollups</c> Mongo collection.
/// </summary>
public sealed record RiotApiUsageReadModel
{
    /// <summary>The resolved window key echoed back: <c>1h</c> / <c>24h</c> / <c>7d</c> / <c>30d</c>.</summary>
    public string Window { get; init; } = string.Empty;

    /// <summary>Lower time bound the metrics were aggregated from (UTC).</summary>
    public DateTime SinceUtc { get; init; }

    /// <summary>When the response was computed (UTC).</summary>
    public DateTime GeneratedAtUtc { get; init; }

    public long TotalCalls { get; init; }

    /// <summary>Count of non-2xx/3xx outcomes (transport faults, 429, 5xx).</summary>
    public long TotalErrors { get; init; }

    /// <summary>Errors / total calls in [0, 1]; 0 when there were no calls.</summary>
    public double ErrorRate { get; init; }

    /// <summary>Mean per-attempt round-trip latency in milliseconds.</summary>
    public double AvgLatencyMs { get; init; }

    public IReadOnlyList<RiotApiEndpointUsageReadModel> Endpoints { get; init; } = [];

    public IReadOnlyList<RiotApiStatusCountReadModel> StatusCodes { get; init; } = [];

    public IReadOnlyList<RiotApiUsageBucketReadModel> TimeSeries { get; init; } = [];

    /// <summary>Latest rate-limit header snapshot in the window, or null when none was seen.</summary>
    public RiotApiRateLimitReadModel? RateLimit { get; init; }

    /// <summary>Calls attributed to each caller process, ordered by <c>Calls</c> descending.</summary>
    public IReadOnlyList<RiotApiCallerUsageReadModel> CallerBreakdown { get; init; } = [];

    /// <summary>Budget-headroom estimate, always computed over the last 7 days.</summary>
    public RiotApiHeadroomReadModel Headroom { get; init; } = new();
}

/// <summary>Per-endpoint rollup row (ordered by <see cref="Calls"/> desc).</summary>
public sealed record RiotApiEndpointUsageReadModel
{
    public string Endpoint { get; init; } = string.Empty;

    public long Calls { get; init; }

    public long Successes { get; init; }

    public long Errors { get; init; }

    public double AvgLatencyMs { get; init; }

    public DateTime LastCalledAtUtc { get; init; }

    /// <summary>Freshest <c>X-Method-Rate-Limit</c> header seen for this endpoint, or null.</summary>
    public string? MethodRateLimit { get; init; }

    /// <summary>Freshest <c>X-Method-Rate-Limit-Count</c> header seen for this endpoint, or null.</summary>
    public string? MethodRateLimitCount { get; init; }
}

/// <summary>One status-code histogram row. <c>0</c> = transport fault (no response).</summary>
public sealed record RiotApiStatusCountReadModel
{
    public int StatusCode { get; init; }

    public long Count { get; init; }
}

/// <summary>One time bucket of the call-volume series (chronological).</summary>
public sealed record RiotApiUsageBucketReadModel
{
    public DateTime BucketUtc { get; init; }

    public long Calls { get; init; }

    public long Errors { get; init; }

    /// <summary>Subset of <see cref="Calls"/> that landed a 429.</summary>
    public long Retries { get; init; }
}

/// <summary>Calls attributed to one caller process. <c>"unknown"</c> when unattributed.</summary>
public sealed record RiotApiCallerUsageReadModel
{
    public string Caller { get; init; } = string.Empty;

    public long Calls { get; init; }

    public long Errors { get; init; }
}

/// <summary>
/// Budget-headroom estimate: how many more tracked accounts fit. Always computed over the last 7
/// days, per routing host, since Riot meters each host separately; the host with the fewest
/// additional accounts, <see cref="BindingRoute"/>, sets <see cref="AdditionalAccountsHeadroom"/>.
/// <see cref="SufficientData"/> is false, with only the window and account fields set, when the
/// history is shorter than the required window, no account is tracked, or no host returned a
/// rate-limit header: the estimate is withheld rather than extrapolated.
/// </summary>
public sealed record RiotApiHeadroomReadModel
{
    public bool SufficientData { get; init; }

    /// <summary>Hours of route-keyed history the rates were measured over (at most 7 days).</summary>
    public double ObservedWindowHours { get; init; }

    public double RequiredWindowHours { get; init; }

    public long TrackedAccounts { get; init; }

    /// <summary>The binding host's figure: the fewest additional accounts any host can absorb.</summary>
    public long? AdditionalAccountsHeadroom { get; init; }

    /// <summary>The routing host that caps <see cref="AdditionalAccountsHeadroom"/>.</summary>
    public string? BindingRoute { get; init; }

    /// <summary>Every host with traffic, the binding one first (fewest additional accounts).</summary>
    public IReadOnlyList<RiotRouteHeadroomReadModel> Routes { get; init; } = [];
}

/// <summary>
/// One routing host's headroom: its calls/day over the covered span, that cost per tracked
/// account, and what is left under the binding window of the limit it advertised. The limit-based
/// fields are null when the host returned no parseable <c>X-App-Rate-Limit</c> header.
/// </summary>
public sealed record RiotRouteHeadroomReadModel
{
    public string Route { get; init; } = string.Empty;

    /// <summary>The route's budget family: regional and platform budgets are never added.</summary>
    public RiotRouteKind Kind { get; init; }

    public double ObservedCallsPerDay { get; init; }

    public double CallsPerAccountPerDay { get; init; }

    public RiotApiBindingLimitReadModel? BindingLimit { get; init; }

    public double? SpareCallsPerDay { get; init; }

    /// <summary>Floor of the host's spare capacity divided by its per-account cost.</summary>
    public long? AdditionalAccountsHeadroom { get; init; }
}

/// <summary>
/// The app rate-limit window with the smallest sustained-load daily ceiling among those Riot
/// returned: the one that binds first under sustained traffic.
/// </summary>
public sealed record RiotApiBindingLimitReadModel
{
    public long Limit { get; init; }

    public int WindowSeconds { get; init; }

    public double MaxCallsPerDay { get; init; }
}

/// <summary>
/// The most recent rate-limit header snapshot in the window: Riot's <c>X-*-Rate-Limit[-Count]</c>
/// header strings (e.g. <c>20:1,100:120</c>), verbatim, for the panel to parse.
/// </summary>
public sealed record RiotApiRateLimitReadModel
{
    public DateTime ObservedAtUtc { get; init; }

    public string? AppRateLimit { get; init; }

    public string? AppRateLimitCount { get; init; }

    public string? MethodRateLimit { get; init; }

    public string? MethodRateLimitCount { get; init; }

    public int? RetryAfterSeconds { get; init; }

    public string? RateLimitType { get; init; }
}
