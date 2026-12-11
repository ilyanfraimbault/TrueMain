using Core.Lol.Identifiers;

namespace Ingestor.Options;

/// <summary>
/// Normalizes configured platform identifiers into a clean, deduplicated list.
/// </summary>
public static class PlatformNormalizer
{
    /// <summary>
    /// Trims and upper-cases each configured platform, dropping blank entries and
    /// removing ordinal duplicates while preserving the original order.
    /// </summary>
    /// <param name="platforms">The configured platform identifiers.</param>
    /// <returns>The normalized, deduplicated platform identifiers.</returns>
    public static List<string> Normalize(IEnumerable<string> platforms)
    {
        return platforms
            .Where(platform => !string.IsNullOrWhiteSpace(platform))
            .Select(platform => platform.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// <see cref="Normalize"/>, parsed. A configured list is checked at boot to hold only known
    /// platform ids (<see cref="PlatformScopeValidator"/>: <c>Platforms:Active</c>, and every
    /// section override is a subset of it), so a configured entry always parses. Platforms read
    /// back from the database are not configuration, and keep their own <c>TryParse</c>.
    /// </summary>
    public static IReadOnlyList<PlatformId> Resolve(IEnumerable<string> platforms)
        => Normalize(platforms).Select(PlatformId.Parse).ToList();
}
