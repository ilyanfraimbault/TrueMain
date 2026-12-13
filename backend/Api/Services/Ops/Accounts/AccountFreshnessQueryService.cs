using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Accounts;

/// <summary>One Riot ID to look up.</summary>
public sealed record AccountFreshnessQuery(string GameName, string TagLine, string PlatformId);

/// <summary>
/// The bulk half of the account explorer. The per-Riot-ID explorer traces one player through the
/// whole pipeline, right for an operator and ruinous in a loop; a batch caller gets this cheaper
/// question instead.
/// </summary>
public sealed class AccountFreshnessQueryService(TrueMainDbContext db)
{
    /// <summary>
    /// Answers "do we already track these Riot IDs, and how recently did we ingest them?" for a
    /// whole batch, in one query.
    /// </summary>
    public async Task<IReadOnlyList<AccountFreshnessReadModel>> GetAsync(
        IReadOnlyList<AccountFreshnessQuery> requested,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requested);

        if (requested.Count == 0)
        {
            return [];
        }

        // Case-insensitive on the whole Riot ID: the stored spelling drifts from the live one until
        // AccountRefresh catches up, and a case-sensitive miss would cost the caller a Riot call to
        // rediscover a tracked account. `lower(GameName)` cannot use the index, so this scans, affordable
        // because requests are capped at BatchLimit and come from batch jobs.
        //
        // ToLowerInvariant and Postgres `lower()` can disagree on a few non-ASCII characters (Turkish
        // dotted I). Left as is: a disagreement can only miss a row we hold, costing one redundant seed;
        // it can never invent an account or report a stale one as fresh.
        var names = requested
            .Select(entry => entry.GameName.Trim().ToLowerInvariant())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (names.Length == 0)
        {
            return [];
        }

        var rows = await db.RiotAccounts
            .AsNoTracking()
            .Where(account => names.Contains(account.GameName.ToLower()))
            .Select(account => new
            {
                account.Id,
                account.GameName,
                account.TagLine,
                account.PlatformId,
                account.Status,
                account.LastMatchIngestAtUtc,
                account.UpdatedAtUtc
            })
            .ToListAsync(ct);

        // A Riot ID is only unique within a platform: resolve the full triple here rather than push OR-ed
        // IN lists into SQL. Keyed on the tuple, not a joined string, so no separator can merge two
        // players' answers. Two rows can share a Riot ID on one platform (a renamed account and the
        // person who took its old name, until AccountRefresh resolves them): the tie-break is the account
        // explorer's and the profile's, most recent activity then id.
        //
        // Activity falls back to UpdatedAtUtc, not the epoch: ranking a never-ingested row below any
        // ingested one would let a duplicate mask the "tracked but never claimed" case this endpoint
        // exists to surface.
        var byKey = new Dictionary<(string, string, string), (RiotAccountStatus Status, DateTime? LastIngest)>(
            PlatformRiotIdComparer.Instance);
        foreach (var row in rows
                     .OrderByDescending(row => row.LastMatchIngestAtUtc ?? row.UpdatedAtUtc)
                     .ThenBy(row => row.Id))
        {
            var key = Key(row.GameName, row.TagLine ?? string.Empty, row.PlatformId);
            // Ordered above, so the first row for a key wins.
            if (!byKey.ContainsKey(key))
            {
                byKey[key] = (row.Status, row.LastMatchIngestAtUtc);
            }
        }

        return requested
            .Select(entry =>
            {
                var found = byKey.TryGetValue(
                    Key(entry.GameName, entry.TagLine, entry.PlatformId), out var match);

                return new AccountFreshnessReadModel
                {
                    GameName = entry.GameName,
                    TagLine = entry.TagLine,
                    PlatformId = entry.PlatformId,
                    Known = found,
                    Status = found ? match.Status.ToString() : null,
                    LastMatchIngestAtUtc = found ? match.LastIngest : null
                };
            })
            .ToList();
    }

    private static (string PlatformId, string GameName, string TagLine) Key(
        string gameName, string tagLine, string platformId)
        => (platformId.Trim(), gameName.Trim(), tagLine.Trim());

    /// <summary>
    /// Compares a (platform, gameName, tagLine) triple case-insensitively on all three parts.
    /// </summary>
    private sealed class PlatformRiotIdComparer : IEqualityComparer<(string PlatformId, string GameName, string TagLine)>
    {
        public static readonly PlatformRiotIdComparer Instance = new();

        public bool Equals(
            (string PlatformId, string GameName, string TagLine) x,
            (string PlatformId, string GameName, string TagLine) y)
            => StringComparer.OrdinalIgnoreCase.Equals(x.PlatformId, y.PlatformId)
               && StringComparer.OrdinalIgnoreCase.Equals(x.GameName, y.GameName)
               && StringComparer.OrdinalIgnoreCase.Equals(x.TagLine, y.TagLine);

        public int GetHashCode((string PlatformId, string GameName, string TagLine) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.PlatformId),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.GameName),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.TagLine));
    }
}
