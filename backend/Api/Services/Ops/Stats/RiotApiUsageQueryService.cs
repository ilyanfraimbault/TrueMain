using System.Globalization;
using Data;
using Microsoft.EntityFrameworkCore;
using Observability.Metrics;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Health;

namespace TrueMain.Services.Ops.Stats;

/// <summary>
/// Riot API usage for the admin <c>/ops/riot-usage</c> panel: a thin adapter over
/// <see cref="IRiotApiUsageQuery"/>, which owns the Mongo aggregation and window semantics, mapping
/// <see cref="RiotApiUsage"/> onto <see cref="RiotApiUsageReadModel"/>. It also composes the
/// per-host budget headroom from Mongo call volume and the Postgres tracked-account count
/// (<see cref="OverviewQueryService"/>'s read): arithmetic, not persistence, so it lives here.
/// </summary>
public sealed class RiotApiUsageQueryService(
    IRiotApiUsageQuery query,
    IRiotQuotaQuery quotaQuery,
    TrueMainDbContext db,
    TimeProvider clock)
{
    // Below this much observed history a calls/day extrapolation is unreliable: the estimate renders
    // an explicit absent state instead.
    private static readonly TimeSpan MinimumHeadroomWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// The usage read model for the relative <paramref name="window"/> (<c>1h</c> / <c>24h</c> /
    /// <c>7d</c> / <c>30d</c>; anything else is 24h), optionally for one <paramref name="endpoint"/> key.
    /// </summary>
    public async Task<RiotApiUsageReadModel> GetAsync(string? window, string? endpoint, CancellationToken ct)
    {
        var (resolved, key) = ResolveWindow(window);

        var usageTask = query.GetAsync(resolved, endpoint, ct);
        var headroomTask = quotaQuery.GetHeadroomInputsAsync(ct);
        var trackedAccountsTask = db.RiotAccounts.AsNoTracking().CountAsync(ct);

        await Task.WhenAll(usageTask, headroomTask, trackedAccountsTask);

        var usage = await usageTask;
        var headroom = await headroomTask;
        var trackedAccounts = await trackedAccountsTask;

        return new RiotApiUsageReadModel
        {
            Window = key,
            SinceUtc = usage.SinceUtc,
            GeneratedAtUtc = clock.GetUtcNow().UtcDateTime,
            TotalCalls = usage.TotalCalls,
            TotalErrors = usage.TotalErrors,
            ErrorRate = usage.TotalCalls > 0 ? (double)usage.TotalErrors / usage.TotalCalls : 0,
            AvgLatencyMs = usage.AvgLatencyMs,
            Endpoints = usage.Endpoints
                .Select(e => new RiotApiEndpointUsageReadModel
                {
                    Endpoint = e.Endpoint,
                    Calls = e.Calls,
                    Successes = e.Successes,
                    Errors = e.Errors,
                    AvgLatencyMs = e.AvgLatencyMs,
                    LastCalledAtUtc = e.LastCalledAtUtc,
                    MethodRateLimit = e.MethodRateLimit,
                    MethodRateLimitCount = e.MethodRateLimitCount
                })
                .ToList(),
            StatusCodes = usage.StatusCodes
                .Select(s => new RiotApiStatusCountReadModel
                {
                    StatusCode = s.StatusCode,
                    Count = s.Count
                })
                .ToList(),
            TimeSeries = usage.TimeSeries
                .Select(b => new RiotApiUsageBucketReadModel
                {
                    BucketUtc = b.BucketUtc,
                    Calls = b.Calls,
                    Errors = b.Errors,
                    Retries = b.Retries
                })
                .ToList(),
            RateLimit = usage.RateLimit is null
                ? null
                : new RiotApiRateLimitReadModel
                {
                    ObservedAtUtc = usage.RateLimit.ObservedAtUtc,
                    AppRateLimit = usage.RateLimit.AppRateLimit,
                    AppRateLimitCount = usage.RateLimit.AppRateLimitCount,
                    MethodRateLimit = usage.RateLimit.MethodRateLimit,
                    MethodRateLimitCount = usage.RateLimit.MethodRateLimitCount,
                    RetryAfterSeconds = usage.RateLimit.RetryAfterSeconds,
                    RateLimitType = usage.RateLimit.RateLimitType
                },
            CallerBreakdown = usage.CallerBreakdown
                .Select(c => new RiotApiCallerUsageReadModel
                {
                    Caller = c.Caller,
                    Calls = c.Calls,
                    Errors = c.Errors
                })
                .ToList(),
            Headroom = BuildHeadroom(headroom, trackedAccounts, clock.GetUtcNow().UtcDateTime)
        };
    }

    /// <summary>
    /// Maps the query-string window to the Observability window enum and the canonical key echoed back;
    /// anything unknown is 24h. Shared with <see cref="RiotQuotaQueryService"/>, under the same selector.
    /// </summary>
    internal static (RiotUsageWindow Window, string Key) ResolveWindow(string? window)
        => (window?.Trim().ToLowerInvariant()) switch
        {
            "1h" => (RiotUsageWindow.LastHour, "1h"),
            "7d" => (RiotUsageWindow.Last7Days, "7d"),
            "30d" => (RiotUsageWindow.Last30Days, "30d"),
            _ => (RiotUsageWindow.Last24Hours, "24h")
        };

    /// <summary>
    /// Measured cost per account, one routing host at a time: Riot meters each host separately, so a
    /// host's calls/day are divided by tracked accounts and compared against the tightest sustained
    /// ceiling of that host's own limit, never added across hosts. The host with the fewest additional
    /// accounts caps the estimate; new accounts are assumed to cost what current ones do.
    /// </summary>
    /// <remarks>
    /// No estimate with route-keyed history shorter than <see cref="MinimumHeadroomWindow"/> (the rate
    /// is measured over the covered span only), with no tracked accounts, or with no host carrying a
    /// parseable limit header. Calls whose host is <c>"unknown"</c> belong to no budget.
    /// </remarks>
    internal static RiotApiHeadroomReadModel BuildHeadroom(
        RiotHeadroomInputs inputs,
        int trackedAccounts,
        DateTime now)
    {
        var counted = inputs.OldestRouteKeyedBucketUtc ?? now;
        var coverageStart = counted > inputs.SinceUtc ? counted : inputs.SinceUtc;
        var covered = now - coverageStart;
        var insufficient = new RiotApiHeadroomReadModel
        {
            SufficientData = false,
            ObservedWindowHours = Math.Max(0, covered.TotalHours),
            RequiredWindowHours = MinimumHeadroomWindow.TotalHours,
            TrackedAccounts = Math.Max(0, trackedAccounts)
        };

        if (covered < MinimumHeadroomWindow || trackedAccounts <= 0)
        {
            return insufficient;
        }

        var routes = inputs.Routes
            .Where(route => route.Route != RiotQuotaQueryService.UnknownRoute)
            .Select(route => BuildRouteHeadroom(route, covered, trackedAccounts))
            .OrderBy(route => route.AdditionalAccountsHeadroom ?? long.MaxValue)
            .ThenBy(route => route.Route, StringComparer.Ordinal)
            .ToList();

        if (routes.All(route => route.BindingLimit is null))
        {
            return insufficient;
        }

        var binding = routes.FirstOrDefault(route => route.AdditionalAccountsHeadroom is not null);

        return insufficient with
        {
            SufficientData = true,
            AdditionalAccountsHeadroom = binding?.AdditionalAccountsHeadroom,
            BindingRoute = binding?.Route,
            Routes = routes
        };
    }

    /// <summary>
    /// One host's share of the estimate. A host that advertised no parseable limit keeps its
    /// measured cost but gets no spare capacity nor account count — it cannot bind.
    /// </summary>
    internal static RiotRouteHeadroomReadModel BuildRouteHeadroom(
        RiotRouteVolume route,
        TimeSpan covered,
        int trackedAccounts)
    {
        var observedCallsPerDay = route.Calls / covered.TotalDays;
        var callsPerAccountPerDay = observedCallsPerDay / trackedAccounts;
        var bindingLimit = ResolveBindingLimit(route.AppRateLimit);
        var spareCallsPerDay = bindingLimit is null
            ? (double?)null
            : Math.Max(0, bindingLimit.MaxCallsPerDay - observedCallsPerDay);
        var additionalAccounts = spareCallsPerDay is not null && callsPerAccountPerDay > 0
            ? (long)Math.Floor(spareCallsPerDay.Value / callsPerAccountPerDay)
            : (long?)null;

        return new RiotRouteHeadroomReadModel
        {
            Route = route.Route,
            Kind = RiotQuotaQueryService.KindOf(route.Route),
            ObservedCallsPerDay = observedCallsPerDay,
            CallsPerAccountPerDay = callsPerAccountPerDay,
            BindingLimit = bindingLimit,
            SpareCallsPerDay = spareCallsPerDay,
            AdditionalAccountsHeadroom = additionalAccounts
        };
    }

    /// <summary>
    /// Parses <c>X-App-Rate-Limit</c> pairs (<c>"20:1,100:120"</c>, limit:windowSeconds) and picks
    /// the smallest sustained daily ceiling (<c>limit * 86400 / windowSeconds</c>): the window that
    /// binds first under sustained traffic. Null when the header is absent or every pair is malformed.
    /// </summary>
    internal static RiotApiBindingLimitReadModel? ResolveBindingLimit(string? appRateLimit)
    {
        if (string.IsNullOrWhiteSpace(appRateLimit))
        {
            return null;
        }

        RiotApiBindingLimitReadModel? binding = null;
        foreach (var pair in appRateLimit.Split(','))
        {
            var parts = pair.Split(':');
            if (parts.Length != 2
                || !long.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit)
                || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var windowSeconds)
                || windowSeconds <= 0)
            {
                continue;
            }

            var maxCallsPerDay = limit * 86_400.0 / windowSeconds;
            if (binding is null || maxCallsPerDay < binding.MaxCallsPerDay)
            {
                binding = new RiotApiBindingLimitReadModel
                {
                    Limit = limit,
                    WindowSeconds = windowSeconds,
                    MaxCallsPerDay = maxCallsPerDay
                };
            }
        }

        return binding;
    }
}
