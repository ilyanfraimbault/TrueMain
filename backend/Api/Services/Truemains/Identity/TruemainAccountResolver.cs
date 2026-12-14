using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Truemains.Identity;

/// <summary>
/// The one place a public Riot ID becomes an account row: every route taking a player identifier
/// resolves through here, so none can disagree about which account a name tag means.
/// </summary>
/// <remarks>
/// <para>
/// Case-insensitive: a Riot ID reaches us as text someone typed or pasted, not as an identity we
/// issued (the PUUID is that), and Postgres' default collation is case-sensitive.
/// </para>
/// <para>
/// Most recently active row wins. A (gameName, tagLine) pair can collide across regions and Riot
/// IDs are recyclable, so a stale row and a renamed one can share one, which is why
/// <c>IX_riot_accounts_GameName_TagLine_PlatformId</c> is not unique. <c>Id</c> breaks an exact
/// tie so two calls in one request land on the same row.
/// </para>
/// </remarks>
public sealed class TruemainAccountResolver(TrueMainDbContext db)
{
    /// <summary>
    /// Resolves a Riot ID in either public form, <c>Name#TAG</c> or the <c>{gameName}-{tagLine}</c>
    /// slug, to its account, or <c>null</c> when the input is malformed or unknown (404).
    /// </summary>
    public async Task<TruemainAccountRef?> ResolveAsync(string? nameTag, CancellationToken ct)
    {
        if (!NameTagParser.TryParseRiotId(nameTag, out var parsed))
        {
            return null;
        }

        // Lowered equality rather than ILIKE: no LIKE metacharacters in raw input to escape, and
        // `lower(col) = @p` is the exact expression IX_riot_accounts_game_name_tag_line_lower serves.
        // Keep it as is: `ToLower()` on both columns is what EF renders as lower("GameName") /
        // lower("TagLine"), and without the index this is a scan run several times per profile view.
        // Postgres' lower() and .NET's invariant one agree on ASCII, which tag lines are.
        var gameNameLower = parsed.GameName.ToLowerInvariant();
        var tagLineLower = parsed.TagLine.ToLowerInvariant();

        return await db.RiotAccounts
            .AsNoTracking()
            .Where(a => a.GameName.ToLower() == gameNameLower
                        && a.TagLine != null
                        && a.TagLine.ToLower() == tagLineLower)
            .OrderByDescending(a => a.LastMatchIngestAtUtc ?? a.UpdatedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => new TruemainAccountRef(
                a.Id,
                a.Puuid,
                a.GameName,
                a.TagLine,
                a.PlatformId,
                a.ProfileIconId,
                a.SummonerLevel))
            .FirstOrDefaultAsync(ct);
    }
}

/// <summary>
/// The account a public Riot ID resolved to. Casing comes from the row, not the request, so a
/// profile shows the Riot ID as Riot spells it.
/// </summary>
public sealed record TruemainAccountRef(
    Guid Id,
    string Puuid,
    string GameName,
    string? TagLine,
    string PlatformId,
    int ProfileIconId,
    int SummonerLevel);
