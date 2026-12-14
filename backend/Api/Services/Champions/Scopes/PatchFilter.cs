using Core.Lol.Patches;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// The one place that turns a caller-supplied patch string into the canonical <c>major.minor</c>
/// value every champion read compares against.
/// </summary>
/// <remarks>
/// <c>matches."Patch"</c> is an indexed stored generated column holding exactly what
/// <see cref="Normalize"/> returns (<c>Data.Configurations.MatchConfiguration.PatchComputedColumnSql</c>),
/// so a patch filter is a plain equality; a prefix LIKE on <c>GameVersion</c> could not use an
/// index for a parameter. A <see langword="null"/> patch means every patch, no clause at all.
/// </remarks>
internal static class PatchFilter
{
    /// <summary>
    /// Normalises a Riot patch string (<c>16.4.521.123</c>) to the canonical <c>major.minor</c> stored
    /// on aggregates and <c>matches."Patch"</c>. <see langword="null"/> for blank or unparseable input,
    /// which callers treat as every patch rather than a client error.
    /// </summary>
    public static string? Normalize(string? raw)
        => PatchVersion.TryParse(raw, out var patch) ? patch.ToMajorMinor() : null;
}
