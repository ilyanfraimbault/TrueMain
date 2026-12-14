using System.Globalization;

namespace Core.Lol.Patches;

/// <summary>
/// A League of Legends patch in canonical "MAJOR.MINOR" form, with Riot's hotfix build segment (the
/// "521" in "16.4.521") when present.
/// </summary>
public readonly record struct PatchVersion(int Major, int Minor, int? Build = null) : IComparable<PatchVersion>
{
    public static PatchVersion Parse(string value)
    {
        if (!TryParse(value, out var version))
        {
            throw new ArgumentException($"Invalid patch version: '{value}'.", nameof(value));
        }

        return version;
    }

    public static bool TryParse(string? value, out PatchVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var segments = value.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length < 2
            || !int.TryParse(segments[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(segments[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minor))
        {
            return false;
        }

        // A non-numeric third segment is ignored rather than failing the parse: major.minor is what matters.
        int? build = null;
        if (segments.Length >= 3
            && int.TryParse(segments[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedBuild))
        {
            build = parsedBuild;
        }

        version = new PatchVersion(major, minor, build);
        return true;
    }

    /// <summary>
    /// String-to-string normalization, for callers that persist or compare patch strings without
    /// parsing them:
    /// <list type="bullet">
    ///   <item>null / empty / whitespace → empty string;</item>
    ///   <item>2+ dot-separated segments → the first two joined ("16.4.521.123" → "16.4"), not
    ///   validated as numeric;</item>
    ///   <item>a single segment ("16", "abc") → the input unchanged.</item>
    /// </list>
    /// Use <see cref="Parse"/> / <see cref="TryParse"/> for a typed <see cref="PatchVersion"/>.
    /// </summary>
    public static string Normalize(string? gameVersion)
    {
        if (string.IsNullOrWhiteSpace(gameVersion))
        {
            return string.Empty;
        }

        var segments = gameVersion.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return segments.Length >= 2 ? $"{segments[0]}.{segments[1]}" : gameVersion;
    }

    public override string ToString()
        => Build is { } build
            ? string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{build}")
            : string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");

    /// <summary>
    /// The "MAJOR.MINOR" form without the build segment, for patch keys (scopes, CDN URLs, LIKE
    /// prefixes) where a hotfix build must not appear.
    /// </summary>
    public string ToMajorMinor()
        => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");

    public int CompareTo(PatchVersion other)
    {
        var majorComparison = Major.CompareTo(other.Major);
        if (majorComparison != 0)
        {
            return majorComparison;
        }

        var minorComparison = Minor.CompareTo(other.Minor);
        // Null sorts first: a patch without a build comes before its hotfixes.
        return minorComparison != 0 ? minorComparison : Nullable.Compare(Build, other.Build);
    }

    public static bool operator <(PatchVersion left, PatchVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(PatchVersion left, PatchVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(PatchVersion left, PatchVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(PatchVersion left, PatchVersion right) => left.CompareTo(right) >= 0;
}
