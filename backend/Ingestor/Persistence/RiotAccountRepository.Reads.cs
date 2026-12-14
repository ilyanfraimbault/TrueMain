using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Persistence;

/// <summary>
/// Account lookups by key, and the batch selections the refresh and activity-check processes work
/// from.
/// </summary>
public sealed partial class RiotAccountRepository
{
    public Task<RiotAccount?> GetByPuuidAsync(string puuid, CancellationToken ct)
        => db.RiotAccounts.FirstOrDefaultAsync(a => a.Puuid == puuid, ct);

    public Task<RiotAccount?> GetByKeyAsync(string platformId, string puuid, CancellationToken ct)
        => db.RiotAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.PlatformId == platformId && a.Puuid == puuid, ct);

    public async Task<HashSet<string>> GetExistingPuuidsAsync(IReadOnlyCollection<string> puuids, CancellationToken ct)
    {
        if (puuids.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var puuidArray = puuids.Distinct(StringComparer.Ordinal).ToArray();
        var found = await db.RiotAccounts
            .AsNoTracking()
            .Where(a => puuidArray.Contains(a.Puuid))
            .Select(a => a.Puuid)
            .ToListAsync(ct);

        return found.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<Dictionary<AccountKey, RiotAccount>> GetByKeysAsync(
        IReadOnlyCollection<AccountKey> accounts,
        CancellationToken ct)
    {
        var result = new Dictionary<AccountKey, RiotAccount>();
        if (accounts.Count == 0)
        {
            return result;
        }

        foreach (var grouping in accounts
                     .Distinct()
                     .GroupBy(a => a.PlatformId, StringComparer.OrdinalIgnoreCase))
        {
            var platformId = grouping.Key;
            var puuids = grouping.Select(a => a.Puuid).Distinct(StringComparer.Ordinal).ToList();

            var riotAccounts = await db.RiotAccounts
                .Where(a => a.PlatformId == platformId && puuids.Contains(a.Puuid))
                .ToListAsync(ct);

            foreach (var account in riotAccounts)
            {
                result[new AccountKey(account.PlatformId, account.Puuid)] = account;
            }
        }

        return result;
    }

    public Task<bool> ExistsByPuuidAsync(string puuid, CancellationToken ct)
        => db.RiotAccounts.AnyAsync(a => a.Puuid == puuid, ct);

    public async Task<HashSet<string>> GetProfileFreshPuuidsAsync(
        IReadOnlyCollection<string> puuids,
        DateTime freshSinceUtc,
        CancellationToken ct)
    {
        if (puuids.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var puuidArray = puuids.Distinct(StringComparer.Ordinal).ToArray();
        var found = await db.RiotAccounts
            .AsNoTracking()
            .Where(a => puuidArray.Contains(a.Puuid)
                        && a.LastProfileSyncAtUtc != null
                        && a.LastProfileSyncAtUtc >= freshSinceUtc)
            .Select(a => a.Puuid)
            .ToListAsync(ct);

        return found.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<List<RiotAccount>> GetAccountsForRefreshAsync(int batchSize, CancellationToken ct)
    {
        // Prioritisation, in order:
        //
        // Priority 0 (incomplete-identity truemains, no quota): these back the public surfaces (/truemains,
        //   /profile) and AccountRefresh is the only writer of that identity (account-v1). When the backlog is
        //   large the entire batch drains it.
        //
        // Priority 0.5 (incomplete-identity non-truemains, capped at 50 %): the harvest inserts PUUID-only
        //   accounts continuously. An account with no Riot ID cannot be recovered once its PUUID stops
        //   resolving, so backfilling it is high value. Capped at half the remaining batch so it never starves
        //   truemain rank refresh.
        //
        // Priority 1 (75 % truemain / 25 % non-truemain): the remaining capacity. Truemains matter more because
        //   they back public surfaces; the 25 % prevents starvation. Underflow in either bucket is rebalanced to
        //   the other so the batch always fills when work is available.
        var safe = Math.Max(1, batchSize);

        var truemainKeys = db.MainChampionStats
            .AsNoTracking()
            .Where(s => s.IsMain && s.IsActive)
            .Select(s => new { s.PlatformId, s.Puuid });

        // Rank-score ordering applies to the P1 truemain bucket only:
        //   1. identity-missing prefix (incomplete GameName/TagLine first)
        //   2. rank score DESCENDING, NULLS LAST: unranked accounts (Score == null) stay eligible but yield to
        //      ranked ones.
        //   3. UpdatedAtUtc ASCENDING (final tiebreaker, prevents starvation).
        // The score is the denormalised riot_accounts."Score" column, kept in lock-step with the latest rank by
        // RankSnapshotWriter -> Core.Lol.Ranking.RankScore (the single source of the coefficients); this layer
        // only reads it.
        // EF's ThenByDescending on a nullable column emits plain DESC, which on Postgres sorts NULLs FIRST; the
        // leading `a.Score == null` key flips that to NULLS LAST.
        // The identity buckets and the P1 non-truemain bucket keep their oldest-first drain order.

        // ── Priority 0: incomplete-identity truemains (no quota) ─────────
        // Oldest-first: every row here is identity-incomplete, so a recently-updated high-rank account must not
        // jump ahead of older ones.
        var selected = await db.RiotAccounts
            .Where(a => a.Status == RiotAccountStatus.Active
                        && (string.IsNullOrEmpty(a.GameName) || string.IsNullOrEmpty(a.TagLine))
                        && truemainKeys.Any(m => m.PlatformId == a.PlatformId && m.Puuid == a.Puuid))
            .OrderBy(a => a.UpdatedAtUtc)
            .Take(safe)
            .ToListAsync(ct);

        var remaining = safe - selected.Count;
        if (remaining <= 0)
        {
            return selected;
        }

        var pickedIds = selected.Select(a => a.Id).ToHashSet();

        // ── Priority 0.5: incomplete-identity non-truemains (capped 50 %) ─
        // A dedicated share so harvested PUUID-only accounts keep up with discovery inflow, capped at half the
        // remaining batch so a large backlog cannot starve truemain refresh. Oldest-first.
        var identityQuota = Math.Max(1, (int)Math.Ceiling(remaining * 0.5d));
        var incompleteOthers = await db.RiotAccounts
            .Where(a => a.Status == RiotAccountStatus.Active
                        && (string.IsNullOrEmpty(a.GameName) || string.IsNullOrEmpty(a.TagLine))
                        && !truemainKeys.Any(m => m.PlatformId == a.PlatformId && m.Puuid == a.Puuid))
            .OrderBy(a => a.UpdatedAtUtc)
            .Take(identityQuota)
            .ToListAsync(ct);

        foreach (var account in incompleteOthers)
        {
            pickedIds.Add(account.Id);
        }

        selected.AddRange(incompleteOthers);
        remaining -= incompleteOthers.Count;
        if (remaining <= 0)
        {
            return selected;
        }

        // ── Priority 1: 75 % truemains ───────────────────────────────────
        var truemainQuota = (int)Math.Ceiling(remaining * 0.75d);

        var truemains = await db.RiotAccounts
            .Where(a => a.Status == RiotAccountStatus.Active
                        && !pickedIds.Contains(a.Id)
                        && truemainKeys.Any(m => m.PlatformId == a.PlatformId && m.Puuid == a.Puuid))
            .OrderBy(a =>
                (string.IsNullOrEmpty(a.GameName) || string.IsNullOrEmpty(a.TagLine))
                    ? 0
                    : 1)
            .ThenBy(a => a.Score == null)
            .ThenByDescending(a => a.Score)
            .ThenBy(a => a.UpdatedAtUtc)
            .Take(truemainQuota)
            .ToListAsync(ct);

        foreach (var picked in truemains)
        {
            pickedIds.Add(picked.Id);
        }

        var leftover = remaining - truemains.Count;
        if (leftover <= 0)
        {
            selected.AddRange(truemains);
            return selected;
        }

        // ── Priority 1: 25 % non-truemains (absorbs any truemain underflow) ─
        // Identity-missing first, then oldest-first; score ordering is for truemains only.
        var others = await db.RiotAccounts
            .Where(a => a.Status == RiotAccountStatus.Active
                        && !pickedIds.Contains(a.Id)
                        && !truemainKeys.Any(m => m.PlatformId == a.PlatformId && m.Puuid == a.Puuid))
            .OrderBy(a =>
                (string.IsNullOrEmpty(a.GameName) || string.IsNullOrEmpty(a.TagLine))
                    ? 0
                    : 1)
            .ThenBy(a => a.UpdatedAtUtc)
            .Take(leftover)
            .ToListAsync(ct);

        selected.AddRange(truemains);
        selected.AddRange(others);
        return selected;
    }

    public Task<List<AccountKey>> GetAccountsForActivityCheckAsync(
        DateTime cutoff, DateTime observedSince, int batchSize, CancellationToken ct)
    {
        // Not on IsActive: this is the way back for a deactivated main. Seen in a match and read since observedSince: skip.
        var accounts = db.RiotAccounts.AsNoTracking()
            .Where(account => account.Status == RiotAccountStatus.Active
                              && db.MainChampionStats.Any(stat =>
                                  stat.PlatformId == account.PlatformId && stat.Puuid == account.Puuid && stat.IsMain)
                              && (account.LastSeenInMatchAtUtc == null || account.LastSeenInMatchAtUtc < observedSince
                                  || account.LastActivityCheckAtUtc == null || account.LastActivityCheckAtUtc < observedSince));

        if (cutoff > DateTime.MinValue)
        {
            accounts = accounts.Where(a => a.LastActivityCheckAtUtc == null || a.LastActivityCheckAtUtc < cutoff);
        }

        // Within the due set, a main never mastery-read goes first: the truemain score needs it.
        return accounts
            .OrderBy(a => a.LastActivityCheckAtUtc == null ? 0 : 1)
            .ThenBy(a => db.MainChampionStats.Any(s =>
                s.PlatformId == a.PlatformId && s.Puuid == a.Puuid && s.IsMain && s.MasteryPoints == null) ? 0 : 1)
            .ThenBy(a => a.LastActivityCheckAtUtc)
            .Take(Math.Max(1, batchSize))
            .Select(a => new AccountKey(a.PlatformId, a.Puuid))
            .ToListAsync(ct);
    }
}
