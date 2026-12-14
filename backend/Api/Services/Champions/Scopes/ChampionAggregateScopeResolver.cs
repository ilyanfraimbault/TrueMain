using Core.Lol.Patches;
using Data.Entities;

namespace TrueMain.Services.Champions.Scopes;

internal static class ChampionAggregateScopeResolver
{
    public static string? ResolvePatchVersion(
        IEnumerable<ChampionAggregateScope> scopes,
        string? requestedPatch)
    {
        if (!string.IsNullOrWhiteSpace(requestedPatch))
        {
            return NormalizeRequestedPatch(requestedPatch);
        }

        return ResolvePatchVersion(scopes.Select(scope => scope.GameVersion), requestedPatch);
    }

    public static string? ResolvePatchVersion(
        IEnumerable<string> gameVersions,
        string? requestedPatch)
    {
        if (!string.IsNullOrWhiteSpace(requestedPatch))
        {
            return NormalizeRequestedPatch(requestedPatch);
        }

        return gameVersions
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(ParsePatchVersion)
            .FirstOrDefault();
    }

    /// <summary>
    /// Deduplicated and newest first: the order every default-patch walk uses, and the one place the
    /// "which patch is newer" comparison lives.
    /// </summary>
    public static IReadOnlyList<string> OrderNewestFirst(IEnumerable<string> gameVersions)
        => [.. gameVersions.Distinct(StringComparer.Ordinal).OrderByDescending(ParsePatchVersion)];

    /// <summary>
    /// The patch the patch-less public reads default to: walking back from the newest, the first one
    /// with at least <paramref name="minLines"/> <c>(champion, lane)</c> lines above the directory's
    /// min-sample floor.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "Newest patch with any row" would put the site on a patch its own directory filters down to
    /// nothing until enough games land; a patch becomes current only once it can fill the page.
    /// </para>
    /// <para>
    /// Falls back to the newest patch when nothing clears the bar: a thin directory is honest, an
    /// empty one is not. The same fallback makes a non-positive <paramref name="minLines"/> the
    /// off-switch.
    /// </para>
    /// </remarks>
    /// <param name="gameVersions">Candidate patches, in any order.</param>
    /// <param name="linesPastFloorByPatch">
    /// Lines clearing the floor, per patch, keyed like <paramref name="gameVersions"/>. A patch absent
    /// from the lookup counts as zero, so an unmeasured candidate never wins.
    /// </param>
    /// <param name="minLines">The bar, <c>ChampionsList:MinServablePatchLines</c>.</param>
    public static string? ResolveServablePatch(
        IEnumerable<string> gameVersions,
        IReadOnlyDictionary<string, int> linesPastFloorByPatch,
        int minLines)
    {
        var ordered = OrderNewestFirst(gameVersions);
        if (minLines <= 0)
        {
            return ordered.FirstOrDefault();
        }

        foreach (var gameVersion in ordered)
        {
            if (linesPastFloorByPatch.GetValueOrDefault(gameVersion) >= minLines)
            {
                return gameVersion;
            }
        }

        return ordered.FirstOrDefault();
    }

    /// <summary>
    /// The most recent patch whose dominant-position games clear <paramref name="minGames"/>, or null.
    /// For player-scoped views: a player's latest patch is often too thin to rank, and defaulting to
    /// the global latest would render an empty state.
    /// </summary>
    public static string? ResolveLatestPatchAboveFloor(
        IEnumerable<(string GameVersion, string Position, int Games)> rows,
        int minGames)
        => DominantPositionGamesByPatch(rows)
            .Where(patch => patch.Value >= minGames)
            .Select(patch => patch.Key)
            .OrderByDescending(ParsePatchVersion)
            .FirstOrDefault();

    /// <summary>
    /// The patch the public, patch-less champion page defaults to: the newest whose dominant position
    /// holds at least <c>min(<paramref name="minGames"/>, half the busiest candidate's games)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The absolute bar keeps a popular champion off a patch released hours ago, whose build tree is
    /// still shallow. The relative bar keeps a champion that never reaches it from staying on the
    /// previous patch for a whole patch: it moves once the new one holds half of what the old did.
    /// The busiest patch always clears its own half, so this never returns null on non-empty input.
    /// </para>
    /// <para>
    /// A non-positive <paramref name="minGames"/> is the off-switch: the newest patch with any row.
    /// </para>
    /// </remarks>
    public static string? ResolveFilledPatch(
        IEnumerable<(string GameVersion, string Position, int Games)> rows,
        int minGames)
    {
        var gamesByPatch = DominantPositionGamesByPatch(rows);
        var newestFirst = OrderNewestFirst(gamesByPatch.Keys);
        if (minGames <= 0 || gamesByPatch.Count == 0)
        {
            return newestFirst.FirstOrDefault();
        }

        // Compared doubled rather than halved, so an odd busiest count needs no rounding.
        var busiest = gamesByPatch.Values.Max();
        return newestFirst.First(patch =>
        {
            var games = gamesByPatch[patch];
            return games >= minGames || 2L * games >= busiest;
        });
    }

    private static Dictionary<string, int> DominantPositionGamesByPatch(
        IEnumerable<(string GameVersion, string Position, int Games)> rows)
        => rows
            .GroupBy(row => row.GameVersion, StringComparer.Ordinal)
            .ToDictionary(
                patchRows => patchRows.Key,
                patchRows => patchRows
                    .Where(row => !string.IsNullOrWhiteSpace(row.Position))
                    .GroupBy(row => row.Position)
                    .Select(positionRows => positionRows.Sum(row => row.Games))
                    .DefaultIfEmpty(0)
                    .Max(),
                StringComparer.Ordinal);

    public static string ResolveDominantPosition(IEnumerable<ChampionAggregateScope> scopes)
        => ResolveDominantPosition(scopes.Select(scope => (scope.Position, scope.Games)));

    public static string ResolveDominantPosition(IEnumerable<(string Position, int Games)> rows)
        => rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Position))
            .GroupBy(row => row.Position)
            .Select(group => new
            {
                Position = group.Key,
                Games = group.Sum(row => row.Games)
            })
            .OrderByDescending(group => group.Games)
            .ThenBy(group => group.Position, StringComparer.Ordinal)
            .Select(group => group.Position)
            .FirstOrDefault() ?? string.Empty;

    private static string? NormalizeRequestedPatch(string requestedPatch)
    {
        // Callers may pass a full Riot version ("16.4.521.123") while aggregates store "major.minor".
        var normalized = PatchVersion.Normalize(requestedPatch);
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private static (int Major, int Minor) ParsePatchVersion(string gameVersion)
    {
        if (string.IsNullOrWhiteSpace(gameVersion))
        {
            return (0, 0);
        }

        var segments = gameVersion.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var major = segments.Length > 0 && int.TryParse(segments[0], out var parsedMajor) ? parsedMajor : 0;
        var minor = segments.Length > 1 && int.TryParse(segments[1], out var parsedMinor) ? parsedMinor : 0;
        return (major, minor);
    }
}
