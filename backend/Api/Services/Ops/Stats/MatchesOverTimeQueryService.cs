using System.Runtime.CompilerServices;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Stats;

/// <summary>Allowed x-axis granularities for the matches-over-time histogram.</summary>
public enum MatchTimeGranularity
{
    Day,
    Week,
    Month,
    Year,
    Patch
}

public sealed class MatchesOverTimeQueryService(TrueMainDbContext db)
{
    public async Task<IReadOnlyList<MatchTimeBucket>> GetAsync(
        MatchTimeGranularity granularity,
        string? region,
        CancellationToken ct)
    {
        var normalizedRegion = Trimmed(region);

        // Patch buckets are categorical, ordered chronologically by each patch's first game, not lexically
        // ("16.10" after "16.4"). The time granularities share one query, parameterised by the validated
        // date_trunc unit.
        FormattableString sql = granularity == MatchTimeGranularity.Patch
            ? BuildPatchSql(normalizedRegion)
            : BuildPeriodSql(TruncUnit(granularity), normalizedRegion);

        var rows = await db.Database.SqlQuery<MatchTimeBucketResult>(sql).ToListAsync(ct);

        return rows
            .Select(row => new MatchTimeBucket { Bucket = row.Bucket, Matches = row.Matches })
            .ToList();
    }

    // Truncated in UTC ("AT TIME ZONE 'UTC'") so bucket boundaries do not depend on the session's
    // TimeZone, and rendered as an ISO-8601 UTC string.
    //
    // SqlQuery turns every interpolation hole into a parameter, but the date_trunc unit must be raw
    // SQL: the validated unit is baked into the format text and region is the sole parameter ({0}).
    private static FormattableString BuildPeriodSql(string truncUnit, string? region)
    {
        // truncUnit comes from TruncUnit() over the validated enum, never from a user, so inlining it is
        // safe. The format text is a plain raw string so its {0} stays a composite-format placeholder.
        var period = $"date_trunc('{truncUnit}', \"GameStartTimeUtc\" AT TIME ZONE 'UTC')";

        var format =
            """
            SELECT
                to_char(@@PERIOD@@, 'YYYY-MM-DD"T"HH24:MI:SS"Z"') AS "Bucket",
                COUNT(*)::bigint AS "Matches"
            FROM matches
            WHERE ({0}::text IS NULL OR "PlatformId" = {0})
            GROUP BY @@PERIOD@@
            ORDER BY @@PERIOD@@
            """.Replace("@@PERIOD@@", period);

        return FormattableStringFactory.Create(format, region);
    }

    // GameVersion normalised to "MAJOR.MINOR" (as PatchVersion.Normalize), patches ordered by their
    // earliest game, so 16.10 follows 16.4.
    private static FormattableString BuildPatchSql(string? region)
        => $"""
            SELECT
                split_part("GameVersion", '.', 1) || '.' || split_part("GameVersion", '.', 2) AS "Bucket",
                COUNT(*)::bigint AS "Matches"
            FROM matches
            WHERE ({region}::text IS NULL OR "PlatformId" = {region})
            GROUP BY split_part("GameVersion", '.', 1) || '.' || split_part("GameVersion", '.', 2)
            ORDER BY min("GameStartTimeUtc")
            """;

    // Only these three constants can ever reach the SQL.
    private static string TruncUnit(MatchTimeGranularity granularity) => granularity switch
    {
        MatchTimeGranularity.Day => "day",
        MatchTimeGranularity.Week => "week",
        MatchTimeGranularity.Month => "month",
        MatchTimeGranularity.Year => "year",
        _ => throw new ArgumentOutOfRangeException(nameof(granularity), granularity, "Not a period granularity.")
    };

    private static string? Trimmed(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record MatchTimeBucketResult(string Bucket, long Matches);
}
