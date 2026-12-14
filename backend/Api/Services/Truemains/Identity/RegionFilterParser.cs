using Core;
using Core.Lol.Identifiers;

namespace TrueMain.Services.Truemains.Identity;

/// <summary>
/// Translates the public <c>?region=</c> parameter into the <c>PlatformId</c> strings stored on
/// <c>riot_accounts</c>. The leaderboard exposes a curated set (<c>europe</c>, <c>americas</c>,
/// <c>korea</c>), matching the UI pills, not every <see cref="RegionalRoute"/>; shard membership
/// still comes from <see cref="RiotRouting.ToRegional"/>, so Riot's grouping is not duplicated.
/// </summary>
public static class RegionFilterParser
{
    /// <summary>
    /// The platform ids of <paramref name="region"/> (case- and whitespace-tolerant), or <c>null</c>
    /// when the slug is missing or unknown: no region filter, every exposed platform.
    /// </summary>
    public static IReadOnlyList<string>? Parse(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
        {
            return null;
        }

        var normalized = region.Trim().ToLowerInvariant();
        var routing = normalized switch
        {
            "europe" => RegionalRoute.Europe,
            "americas" => RegionalRoute.Americas,
            "korea" => RegionalRoute.Asia,
            _ => (RegionalRoute?)null,
        };

        if (routing is null)
        {
            return null;
        }

        var platforms = PlatformsInRoute(routing.Value);

        // The "korea" slug is narrower than RegionalRoute.Asia (which also
        // contains JP1). Drop JP1 here so the filter matches the UI label.
        if (normalized == "korea")
        {
            platforms = platforms.Where(p => p == nameof(PlatformRoute.KR)).ToList();
        }

        return platforms;
    }

    /// <summary>
    /// Every platform the leaderboard exposes: the implicit filter without <c>?region=</c>, mirroring
    /// the UI pills.
    /// </summary>
    public static IReadOnlyList<string> AllExposedPlatforms()
    {
        var europe = Parse("europe") ?? [];
        var americas = Parse("americas") ?? [];
        var korea = Parse("korea") ?? [];
        return europe.Concat(americas).Concat(korea).Distinct().ToList();
    }

    /// <summary>
    /// The exposed slug of a platform, or <c>null</c> when it is not surfaced, so a row is skipped
    /// rather than mislabelled.
    /// </summary>
    public static string? RouteToSlug(string platformId)
    {
        if (!Enum.TryParse<PlatformRoute>(platformId, ignoreCase: true, out var platform))
        {
            return null;
        }

        // Korea is its own slug even though Riot groups KR+JP1 under
        // RegionalRoute.Asia — see Parse for the matching narrowing.
        if (platform == PlatformRoute.KR)
        {
            return "korea";
        }

        if (platform == PlatformRoute.JP1)
        {
            return null;
        }

        return platform.ToRegional() switch
        {
            RegionalRoute.Europe => "europe",
            RegionalRoute.Americas => "americas",
            _ => null,
        };
    }

    private static IReadOnlyList<string> PlatformsInRoute(RegionalRoute route)
        => Enum.GetValues<PlatformRoute>()
            .Where(p => p.ToRegional() == route)
            .Select(p => p.ToString())
            .ToList();
}
