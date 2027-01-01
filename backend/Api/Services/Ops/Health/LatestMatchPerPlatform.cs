using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Ops.Health;

/// <summary>
/// The newest match of one queue on each platform, read with index seeks on
/// <c>IX_matches_platform_queue_game_start</c>: a loose scan walks the distinct platforms, then one
/// backward seek per platform takes its newest match of the queue.
/// </summary>
/// <remarks>
/// A <c>GROUP BY "PlatformId"</c> reads every match of the queue, which grows with the corpus while
/// the answer stays one row per platform, and outlasts the statement timeout on a large table.
/// Ties on the start time keep the highest match id, so the answer does not depend on the plan.
/// </remarks>
internal static class LatestMatchPerPlatform
{
    public static Task<List<LatestMatchRow>> ReadAsync(TrueMainDbContext db, int queueId, CancellationToken ct)
        => db.Database
            .SqlQuery<LatestMatchRow>($"""
                WITH RECURSIVE platforms AS (
                    SELECT min("PlatformId") AS platform FROM matches
                    UNION ALL
                    SELECT (SELECT min(m."PlatformId") FROM matches AS m WHERE m."PlatformId" > platforms.platform)
                    FROM platforms
                    WHERE platforms.platform IS NOT NULL
                )
                SELECT p.platform AS "PlatformId", latest."GameStartTimeUtc", latest."GameVersion"
                FROM platforms AS p
                CROSS JOIN LATERAL (
                    SELECT m."GameStartTimeUtc", m."GameVersion"
                    FROM matches AS m
                    WHERE m."PlatformId" = p.platform AND m."QueueId" = {queueId}
                    ORDER BY m."GameStartTimeUtc" DESC, m."Id" DESC
                    LIMIT 1
                ) AS latest
                WHERE p.platform IS NOT NULL
                ORDER BY p.platform
                """)
            .ToListAsync(ct);
}

internal sealed record LatestMatchRow(string PlatformId, DateTime GameStartTimeUtc, string GameVersion);
