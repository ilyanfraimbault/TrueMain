using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Http;

/// <summary>
/// The <c>patch</c> query parameter, canonicalised into the exact form stored in
/// <c>champion_aggregate_scopes</c>: the reads compare it as an exact string, so
/// <c>?patch=16.4.521</c> would otherwise silently match nothing.
/// </summary>
internal static class PatchParameter
{
    /// <summary>
    /// Normalises a Riot patch string (e.g. <c>16.4.521.123</c>) to the canonical <c>major.minor</c>
    /// form. Returns <c>null</c> for blank input and for anything that does not parse, both meaning
    /// "no patch filter".
    /// </summary>
    /// <remarks>
    /// Delegates to <see cref="PatchFilter.Normalize"/>, which the champion query services call
    /// directly, so the HTTP boundary and the reads cannot canonicalise differently.
    /// </remarks>
    public static string? Normalize(string? raw)
        => PatchFilter.Normalize(raw);
}
