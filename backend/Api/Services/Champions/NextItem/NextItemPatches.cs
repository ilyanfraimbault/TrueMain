using Core.Lol.Patches;
using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Champions.NextItem;

/// <summary>
/// The patches one champion's next-item model is stored for, and the newest of them.
/// </summary>
/// <remarks>
/// <para>
/// The terms table's only index is its grain, which leads with <c>Patch</c> (the model is one
/// range of <c>(Patch, ChampionId, Position)</c>). A <c>SELECT DISTINCT "Patch" … WHERE
/// "ChampionId" = … AND "Position" = …</c> cannot seek that index, so it read the whole table
/// and, seen in production, ran into the statement timeout and failed the request with a 500.
/// </para>
/// <para>
/// The read here walks the distinct patches of the table with a loose index scan (one seek
/// per patch, a dozen values) and keeps those holding a row for the champion at the position,
/// each an index seek on the grain's <c>(Patch, ChampionId, Position)</c> prefix.
/// </para>
/// </remarks>
internal static class NextItemPatches
{
    /// <summary>The patches holding at least one term for the champion at the position.</summary>
    public static async Task<List<string>> LoadStoredAsync(
        TrueMainDbContext db,
        int championId,
        string position,
        CancellationToken ct)
    {
        FormattableString sql = $"""
            WITH RECURSIVE patches AS (
                (SELECT t."Patch"
                 FROM champion_next_item_terms t
                 ORDER BY t."Patch"
                 LIMIT 1)
                UNION ALL
                SELECT (SELECT t."Patch"
                        FROM champion_next_item_terms t
                        WHERE t."Patch" > patches."Patch"
                        ORDER BY t."Patch"
                        LIMIT 1)
                FROM patches
                WHERE patches."Patch" IS NOT NULL
            )
            SELECT patches."Patch" AS "Value"
            FROM patches
            WHERE patches."Patch" IS NOT NULL
              AND EXISTS (
                  SELECT 1
                  FROM champion_next_item_terms t
                  WHERE t."Patch" = patches."Patch"
                    AND t."ChampionId" = {championId}
                    AND t."Position" = {position})
            """;

        return await db.Database.SqlQuery<string>(sql).ToListAsync(ct);
    }

    /// <summary>
    /// The newest of <paramref name="patches"/>, on parsed versions — '16.9' sorts above
    /// '16.19' as a string. Values that do not parse are ignored; null when none is left.
    /// </summary>
    public static string? Newest(IEnumerable<string> patches)
        => patches
            .Select(raw => PatchVersion.TryParse(raw, out var version) ? (Raw: raw, Version: version) : default)
            .Where(entry => entry.Raw is not null)
            .OrderByDescending(entry => entry.Version)
            .Select(entry => entry.Raw)
            .FirstOrDefault();
}
