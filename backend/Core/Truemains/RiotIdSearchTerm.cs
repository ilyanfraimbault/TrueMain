namespace Core.Truemains;

/// <summary>
/// Splits an operator's free-text search term into the two halves of a Riot ID: the ops lists store
/// them in separate columns, so a term matched as one string never finds <c>Name#TAG</c>.
/// </summary>
/// <remarks>
/// Not <c>NameTagParser.TryParseRiotId</c>, which validates a complete Riot ID; this describes a
/// term still being typed and never fails. In Core because both the Mongo seed-request store and
/// the EF candidate query need it, and Data cannot reference Api.
/// </remarks>
public static class RiotIdSearchTerm
{
    /// <summary>
    /// The name and tag fragments to match. Both are null when the term has nothing to search on (blank
    /// or a lone <c>#</c>), which callers read as no filter:
    /// <list type="bullet">
    /// <item>no <c>#</c>: the whole term is the name, and callers also match it against the tag;</item>
    /// <item><c>Name#TAG</c>: both fragments, both required;</item>
    /// <item><c>Name#</c>: the name alone, so results don't vanish between typing the '#' and the first
    /// tag character;</item>
    /// <item><c>#TAG</c>: the tag alone.</item>
    /// </list>
    /// Split on the first <c>#</c>, since game names cannot contain one.
    /// </summary>
    public static (string? Name, string? Tag) Split(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return (null, null);
        }

        var trimmed = term.Trim();
        var hash = trimmed.IndexOf('#');
        if (hash < 0)
        {
            return (trimmed, null);
        }

        var name = trimmed[..hash].Trim();
        var tag = trimmed[(hash + 1)..].Trim();

        return (name.Length == 0 ? null : name, tag.Length == 0 ? null : tag);
    }
}
