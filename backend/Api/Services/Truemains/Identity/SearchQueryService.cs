using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Personas;
using TrueMain.Services.Sql;
using TrueMain.Services.Truemains.Leaderboard;

namespace TrueMain.Services.Truemains.Identity;

public sealed class SearchQueryService(
    TrueMainDbContext db,
    ILogger<SearchQueryService> logger)
{
    private const int DefaultLimit = 10;
    private const int MaxLimit = 25;

    // Same slice the leaderboard row shows, so search and leaderboard surface the same mains.
    private const int TopChampionsPerResult = 3;

    // pg_trgm needs 3+ characters for a selective trigram, but the Score / platform / IsMain filters
    // narrow the set first, so 2 is fine; a single character is not worth serving. Keep in sync with
    // SEARCH_MIN_LENGTH in web/app/composables/useTruemainSearch.ts (no contract enforces it).
    private const int MinQueryLength = 2;

    // The longest meaningful query is a full "Name#TAG"; anything longer is junk, rejected before it
    // reaches the ILIKE. Referenced so the two caps cannot drift.
    private const int MaxQueryLength = NameTagParser.MaxRiotIdLength;

    private static readonly string[] ExposedPlatforms = RegionFilterParser.AllExposedPlatforms().ToArray();

    /// <summary>
    /// Looks up truemains by Riot id. The query is matched case-insensitively
    /// against <c>GameName</c> as a substring (trigram index), optionally
    /// narrowed by a tag line when the caller passes <c>Name#TAG</c>. Results
    /// are capped at <paramref name="limit"/> and ordered so an exact name
    /// match, then the highest-ranked accounts, surface first. Returns an empty
    /// list when the query is too short to search or nothing matches.
    /// </summary>
    public async Task<SearchResponse> SearchAsync(string? query, int? limit, CancellationToken ct)
    {
        var parsed = ParseQuery(query);
        if (parsed is null)
        {
            // A rejected query still leaves a trace, so a "search not responding" report can tell a
            // server-side rejection from a request that never left the client. Length only, not the term.
            logger.LogDebug("[truemain-search] query rejected as unsearchable (length={Length})", query?.Length ?? 0);
            return Empty;
        }

        var (name, tag) = parsed.Value;
        var clampedLimit = limit is > 0 ? Math.Min(limit.Value, MaxLimit) : DefaultLimit;

        // The leaderboard population: search is a faster path into the same list, not a window onto
        // every discovered account.
        var platforms = ExposedPlatforms;

        // Served by the gin_trgm_ops index on riot_accounts."GameName". User wildcards are escaped, and
        // the escape character is passed explicitly: EF's 2-arg ILike emits ESCAPE '', which would make
        // our '\' a literal.
        var pattern = $"%{LikeEscaping.Escape(name)}%";
        var nameLower = name.ToLowerInvariant();

        var accounts = db.RiotAccounts
            .AsNoTracking()
            .Where(a => a.Score != null
                        && platforms.Contains(a.PlatformId)
                        && EF.Functions.ILike(a.GameName, pattern, LikeEscaping.EscapeChar)
                        && db.MainChampionStats.Any(m =>
                            m.PlatformId == a.PlatformId && m.Puuid == a.Puuid && m.IsMain && m.IsActive));

        if (tag is not null)
        {
            // lower() equality, not ILike: EF's 2-arg ILike disables escaping, so a `Name#%` query would
            // match every tag line. Tags are short fixed strings, so exact match is the right contract.
            var tagLower = tag.ToLowerInvariant();
            accounts = accounts.Where(a => a.TagLine != null && a.TagLine.ToLower() == tagLower);
        }

        var rows = await accounts
            // Exact name first, then rank, then name lower()'d as a case-insensitive stable tiebreak (the
            // default collation sorts 'A' before 'a').
            .OrderByDescending(a => a.GameName.ToLower() == nameLower)
            .ThenByDescending(a => a.Score)
            .ThenBy(a => a.GameName.ToLower())
            .Take(clampedLimit)
            .Select(a => new AccountRow(
                a.Id,
                a.Puuid,
                a.GameName,
                a.TagLine,
                a.PlatformId,
                a.ProfileIconId,
                a.SummonerLevel))
            .ToListAsync(ct);

        // A Name#TAG asks for one account, not a person: known players only answer a bare name.
        var players = tag is null
            ? await PersonaSearch.FetchAsync(db, pattern, nameLower, ct)
            : [];

        if (rows.Count == 0)
        {
            logger.LogInformation(
                "[truemain-search] query={Query} tag={Tag} results=0 players={Players}",
                name, tag ?? "any", players.Count);
            return new SearchResponse { Players = players };
        }

        // At most MaxLimit rows, hydrated sequentially on the scoped context; the leaderboard's parallel
        // factory contexts are not worth it here.
        var puuids = rows.Select(r => r.Puuid).ToArray();
        var ranksByAccount = await LatestRankSnapshots.FetchAsync(db, rows.Select(r => r.Id).ToArray(), ct);
        var topChampionsByPuuid = await FetchTopChampionIdsAsync(puuids, ct);
        var positionsByPuuid = await MainPositions.FetchAsync(db, rows.Select(r => r.PlatformId).Distinct().ToArray(), puuids, ct);

        var results = rows
            .Select(r =>
            {
                var rank = ranksByAccount.GetValueOrDefault(r.Id);
                return new SearchResultReadModel
                {
                    Identity = new ProfileIdentityReadModel
                    {
                        GameName = r.GameName,
                        TagLine = r.TagLine,
                        PlatformId = r.PlatformId,
                        ProfileIconId = r.ProfileIconId,
                        SummonerLevel = r.SummonerLevel,
                    },
                    Region = RegionFilterParser.RouteToSlug(r.PlatformId) ?? string.Empty,
                    Ranked = rank is null
                        ? null
                        : new SearchRankedReadModel
                        {
                            Tier = rank.Tier,
                            Division = rank.Division,
                            LeaguePoints = rank.LeaguePoints,
                        },
                    TopChampionIds = topChampionsByPuuid.GetValueOrDefault(r.Puuid) ?? [],
                    Positions = positionsByPuuid.GetValueOrDefault(r.Puuid),
                };
            })
            .ToList();

        logger.LogInformation(
            "[truemain-search] query={Query} tag={Tag} results={Results} players={Players}",
            name, tag ?? "any", results.Count, players.Count);

        return new SearchResponse { Results = results, Players = players };
    }

    /// <summary>
    /// Splits the raw query into a name and an optional tag on '#'. Not on '-': game names contain
    /// hyphens. Null when nothing is searchable.
    /// </summary>
    /// <remarks>
    /// Not <see cref="NameTagParser.TryParseRiotId"/>: that parses a complete Riot ID and falls back
    /// to the last '-', which would turn a typed prefix "Sneaky-Bo" into name "Sneaky", tag "Bo". Only
    /// the length bound (<see cref="MaxQueryLength"/>) is shared.
    /// </remarks>
    private static (string Name, string? Tag)? ParseQuery(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > MaxQueryLength)
        {
            return null;
        }

        var hashIdx = trimmed.IndexOf('#');

        string name;
        string? tag;
        if (hashIdx >= 0)
        {
            name = trimmed[..hashIdx].Trim();
            var rawTag = trimmed[(hashIdx + 1)..].Trim();
            tag = rawTag.Length == 0 ? null : rawTag;
        }
        else
        {
            name = trimmed;
            tag = null;
        }

        return name.Length < MinQueryLength ? null : (name, tag);
    }


    private async Task<Dictionary<string, List<int>>> FetchTopChampionIdsAsync(string[] puuids, CancellationToken ct)
    {
        if (puuids.Length == 0)
        {
            return new Dictionary<string, List<int>>();
        }

        var take = TopChampionsPerResult;
        // Same ROW_NUMBER shape as the leaderboard's top champions, so both show the same mains.
        FormattableString sql = $"""
            WITH ranked AS (
                SELECT
                    m."Puuid" AS "Puuid",
                    m."ChampionId" AS "ChampionId",
                    ROW_NUMBER() OVER (
                        PARTITION BY m."Puuid"
                        ORDER BY m."PlayRate" DESC, m."ChampionMatches" DESC
                    ) AS rn
                FROM main_champion_stats m
                WHERE m."Puuid" = ANY ({puuids})
                  AND m."IsMain" = true
                  AND m."IsActive" = true
            )
            SELECT "Puuid", "ChampionId"
            FROM ranked
            WHERE rn <= {take}
            ORDER BY "Puuid", rn
            """;

        var rows = await db.Database.SqlQuery<ChampionIdRow>(sql).ToListAsync(ct);
        return rows
            .GroupBy(r => r.Puuid)
            .ToDictionary(g => g.Key, g => g.Select(r => r.ChampionId).ToList());
    }

    private static readonly SearchResponse Empty = new();

    private sealed record AccountRow(
        Guid Id,
        string Puuid,
        string GameName,
        string? TagLine,
        string PlatformId,
        int ProfileIconId,
        int SummonerLevel);

    private sealed record ChampionIdRow(string Puuid, int ChampionId);
}
