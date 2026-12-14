namespace TrueMain.Services.Ops.Database;

/// <summary>
/// Least-squares linear projection of database size against time: when does the volume cross a
/// given fill level? A straight line is the honest shape for a roughly constant ingestion rate
/// against a fixed retention window; anything fancier would claim a confidence the data lacks.
/// </summary>
internal static class StorageForecastCalculator
{
    /// <summary>
    /// Below this no projection is offered: two points always fit a line perfectly, so a two-day fit
    /// would report a crossing date with total confidence off one retention pass or backfill.
    /// </summary>
    public const int MinimumPoints = 3;

    /// <summary>
    /// Fits <c>bytes = slope · day + intercept</c> over <paramref name="points"/> and returns the fit
    /// plus the date each threshold is crossed.
    /// </summary>
    /// <remarks>
    /// <see langword="null"/>, "no forecast", never a guess: fewer than <see cref="MinimumPoints"/>
    /// days, every point on one day (zero x variance), or a non-positive slope. A threshold already
    /// below the fitted size yields a past date, which is the right answer.
    /// </remarks>
    public static StorageForecast? Project(
        IReadOnlyList<StorageForecastPoint> points,
        IReadOnlyList<long> thresholdsBytes)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(thresholdsBytes);

        if (points.Count < MinimumPoints)
        {
            return null;
        }

        // x is days since the first sample, so the slope is directly bytes per day, the figure the panel
        // shows.
        var origin = points[0].DateUtc;
        var xs = points.Select(point => (point.DateUtc - origin).TotalDays).ToList();
        var ys = points.Select(point => (double)point.DatabaseBytes).ToList();

        var meanX = xs.Average();
        var meanY = ys.Average();

        var varianceX = xs.Sum(x => (x - meanX) * (x - meanX));
        if (varianceX <= 0)
        {
            return null;
        }

        var covariance = xs.Zip(ys, (x, y) => (x - meanX) * (y - meanY)).Sum();
        var slope = covariance / varianceX;
        var intercept = meanY - (slope * meanX);

        if (slope <= 0)
        {
            return null;
        }

        var crossings = thresholdsBytes
            .Select(threshold => new StorageThresholdCrossing(
                threshold,
                // Clamped to a century in either direction: a near-flat slope pushes the crossing absurdly far
                // out, or far back for a breached threshold; both overflow DateTime and both are noise.
                ProjectCrossing(origin, slope, intercept, threshold)))
            .ToList();

        return new StorageForecast(
            (long)Math.Round(slope),
            crossings);
    }

    /// <summary>
    /// The date the fitted line reaches <paramref name="threshold"/>.
    /// </summary>
    /// <remarks>
    /// The clamp is symmetric on purpose: a breached threshold with a small positive slope gives a
    /// hugely negative <c>days</c>, and <see cref="DateTime.AddDays"/> would throw and take down the
    /// whole <c>GET /ops/db/history</c> response, not just the forecast card.
    /// </remarks>
    private static DateTime? ProjectCrossing(DateTime origin, double slope, double intercept, long threshold)
    {
        var days = (threshold - intercept) / slope;
        return double.IsNaN(days) || double.IsInfinity(days) || Math.Abs(days) > 36_500
            ? null
            : origin.AddDays(days);
    }
}

/// <summary>One observed day of total database size, the forecast's input.</summary>
internal sealed record StorageForecastPoint(DateTime DateUtc, long DatabaseBytes);

/// <summary>The fitted growth rate and the projected crossing of each threshold.</summary>
internal sealed record StorageForecast(
    long BytesPerDay,
    IReadOnlyList<StorageThresholdCrossing> Crossings);

/// <summary>
/// When the fitted line reaches <paramref name="ThresholdBytes"/>. <paramref name="ProjectedAtUtc"/>
/// is null beyond a century in either direction; a past date means the threshold is already passed.
/// </summary>
internal sealed record StorageThresholdCrossing(long ThresholdBytes, DateTime? ProjectedAtUtc);
