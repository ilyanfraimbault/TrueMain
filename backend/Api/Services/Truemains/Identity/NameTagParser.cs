namespace TrueMain.Services.Truemains.Identity;

/// <summary>
/// Parses the public <c>{gameName}-{tagLine}</c> URL slug (<c>/truemains/Phantasm-EUW1</c>). The
/// separator is the last <c>-</c>, since game names can contain hyphens and tag lines are short
/// alphanumeric strings.
/// </summary>
public static class NameTagParser
{
    public static bool TryParse(string? nameTag, out (string GameName, string TagLine) parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(nameTag))
        {
            return false;
        }

        var idx = nameTag.LastIndexOf('-');
        if (idx <= 0 || idx == nameTag.Length - 1)
        {
            return false;
        }

        var gameName = nameTag[..idx];
        var tagLine = nameTag[(idx + 1)..];
        if (string.IsNullOrWhiteSpace(gameName) || string.IsNullOrWhiteSpace(tagLine))
        {
            return false;
        }

        parsed = (gameName, tagLine);
        return true;
    }

    /// <summary>
    /// Upper bound on a Riot ID accepted by <see cref="TryParseRiotId"/>: the database caps the stored
    /// halves well below it, so anything longer is junk and is rejected before a query. Mirrors
    /// <c>SearchQueryService.MaxQueryLength</c>. Not applied by <see cref="TryParse"/>, which stays a
    /// bare separator split.
    /// </summary>
    public const int MaxRiotIdLength = 64;

    /// <summary>
    /// Parses a Riot ID as a player types it, <c>Name#TAG</c>, falling back to the slug form of
    /// <see cref="TryParse"/> when there is no <c>#</c>, so one parser serves query parameters and
    /// route segments alike.
    /// </summary>
    /// <remarks>
    /// The single definition of a well-formed Riot ID, shared by the controllers (a failure is a 400)
    /// and <c>TruemainAccountResolver</c> (reachable outside MVC), so the two never disagree.
    /// </remarks>
    public static bool TryParseRiotId(string? riotId, out (string GameName, string TagLine) parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(riotId) || riotId.Length > MaxRiotIdLength)
        {
            return false;
        }

        var trimmed = riotId.Trim();
        var hash = trimmed.IndexOf('#');
        if (hash < 0)
        {
            return TryParse(trimmed, out parsed);
        }

        // The first '#' separates the two halves: Riot game names cannot
        // contain one, so a second '#' is part of a junk tag and fails below.
        var gameName = trimmed[..hash].Trim();
        var tagLine = trimmed[(hash + 1)..].Trim();
        if (gameName.Length == 0 || tagLine.Length == 0 || tagLine.Contains('#'))
        {
            return false;
        }

        parsed = (gameName, tagLine);
        return true;
    }
}
