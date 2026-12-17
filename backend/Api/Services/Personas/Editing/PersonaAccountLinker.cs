using Core.Lol.Identifiers;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;
using TrueMain.Requests.Ops;
using TrueMain.Services.Ops.Accounts;
using TrueMain.Services.Personas.Conflicts;

namespace TrueMain.Services.Personas.Editing;

/// <summary>
/// The account side of <see cref="PersonaUpsertService"/>: links each listed Riot ID to the tracked
/// account it answers to, records a claim on an account another persona holds as a conflict, and
/// seeds an untracked one when asked.
/// </summary>
public sealed class PersonaAccountLinker(
    TrueMainDbContext db,
    ISeedRequestService seedRequestService,
    PersonaConflictRecorder conflicts,
    TimeProvider clock)
{
    // What a source serialises when it has no value (`undefined` or `null` as text): never a Riot ID
    // worth storing, let alone seeding.
    private static readonly HashSet<string> PlaceholderNames =
        new(StringComparer.OrdinalIgnoreCase) { "undefined", "null", "none", "nan" };

    public async Task<PersonaAccountUpsertResult> MergeAccountAsync(
        Persona persona,
        PersonaAccountEntry entry,
        PersonaSource source,
        bool seedMissing,
        PersonaExclusions exclusions,
        CancellationToken ct)
    {
        var gameName = entry.GameName?.Trim() ?? string.Empty;
        var tagLine = entry.TagLine?.Trim().TrimStart('#') ?? string.Empty;
        var result = new PersonaAccountUpsertResult
        {
            GameName = gameName,
            TagLine = tagLine,
            PlatformId = entry.PlatformId?.Trim().ToUpperInvariant() ?? string.Empty,
        };

        if (gameName.Length is 0 or > 32 || tagLine.Length is 0 or > 8
            || PlaceholderNames.Contains(gameName) || PlaceholderNames.Contains(tagLine)
            || !PlatformId.TryParse(result.PlatformId, out var platformId))
        {
            return result with { Status = AccountStatus.Invalid };
        }

        var platform = platformId.Value;
        var nameLower = gameName.ToLowerInvariant();
        var tagLower = tagLine.ToLowerInvariant();
        if (exclusions.Excludes(platform, gameName, tagLine))
        {
            return result with { Status = AccountStatus.Excluded };
        }

        var listed = persona.Accounts.FirstOrDefault(a =>
            a.PlatformId == platform
            && string.Equals(a.GameName, gameName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.TagLine, tagLine, StringComparison.OrdinalIgnoreCase));
        if (listed is not null)
        {
            if (listed.RiotAccountId is null
                && await ResolveAsync(persona, platform, nameLower, tagLower, ct) is { } resolved)
            {
                if (exclusions.Excludes(resolved))
                {
                    return result with { Status = AccountStatus.Excluded };
                }

                if (await HolderAsync(persona, resolved, ct) is { } holder)
                {
                    await conflicts.RecordAsync(persona, holder, listed.GameName, listed.TagLine, platform, resolved, source, ct);
                    return result with { Status = AccountStatus.Conflict };
                }

                listed.RiotAccountId = resolved;
                listed.ResolvedAtUtc = clock.GetUtcNow().UtcDateTime;
            }

            return result with { Status = listed.RiotAccountId is not null ? AccountStatus.Linked : UnlinkedStatus(platform) };
        }

        var ownedElsewhere = await db.PersonaAccounts
            .AsNoTracking()
            .Where(a => a.PlatformId == platform
                        && a.GameName.ToLower() == nameLower
                        && a.TagLine.ToLower() == tagLower)
            .Select(a => new { a.PersonaId, a.RiotAccountId })
            .FirstOrDefaultAsync(ct);
        if (ownedElsewhere is not null)
        {
            if (ownedElsewhere.RiotAccountId is { } heldId && exclusions.Excludes(heldId))
            {
                return result with { Status = AccountStatus.Excluded };
            }

            await conflicts.RecordAsync(
                persona, ownedElsewhere.PersonaId, gameName, tagLine, platform, ownedElsewhere.RiotAccountId, source, ct);
            return result with { Status = AccountStatus.Conflict };
        }

        var accountId = await ResolveAsync(persona, platform, nameLower, tagLower, ct);
        if (accountId is { } id && exclusions.Excludes(id))
        {
            return result with { Status = AccountStatus.Excluded };
        }

        if (accountId is { } heldElsewhere && await HolderAsync(persona, heldElsewhere, ct) is { } owner)
        {
            await conflicts.RecordAsync(persona, owner, gameName, tagLine, platform, heldElsewhere, source, ct);
            return result with { Status = AccountStatus.Conflict };
        }

        persona.Accounts.Add(new PersonaAccount
        {
            GameName = gameName,
            TagLine = tagLine,
            PlatformId = platform,
            RiotAccountId = accountId,
            ResolvedAtUtc = accountId is null ? null : clock.GetUtcNow().UtcDateTime,
            Source = source,
        });

        if (accountId is not null)
        {
            return result with { Status = AccountStatus.Linked };
        }

        // Only on an ingested platform: match ingestion never claims a candidate elsewhere, so a seed
        // there spends Riot budget for nothing, and a guessed platform mostly ends on a summoner-v4 404.
        if (!SeedRequestService.IsTrackedPlatform(platform))
        {
            return result with { Status = AccountStatus.Untracked };
        }

        if (!seedMissing)
        {
            return result with { Status = AccountStatus.Pending };
        }

        var seed = await seedRequestService.CreateAsync(new SeedRequestInput(gameName, tagLine, platform), ct);
        return result with { Status = seed.IsOk ? AccountStatus.Seeded : AccountStatus.Pending };
    }

    /// <summary>
    /// Retries the persona's accounts no tracked account answered to before this call, the ones the
    /// payload did not list again (<see cref="MergeAccountAsync"/> resolved those).
    /// </summary>
    public async Task ResolvePendingAsync(
        Persona persona, List<PersonaAccount> pendingBefore, PersonaExclusions exclusions, CancellationToken ct)
    {
        foreach (var pending in pendingBefore.Where(a => a.RiotAccountId is null))
        {
            var id = await ResolveAsync(
                persona, pending.PlatformId, pending.GameName.ToLowerInvariant(), pending.TagLine.ToLowerInvariant(), ct);
            if (id is not { } resolved || exclusions.Excludes(resolved))
            {
                continue;
            }

            if (await HolderAsync(persona, resolved, ct) is { } holder)
            {
                // The account this Riot ID now answers to was renamed into it while another persona held it under
                // its former name: the same decision as a fresh claim.
                await conflicts.RecordAsync(
                    persona, holder, pending.GameName, pending.TagLine, pending.PlatformId, resolved, pending.Source, ct);
                continue;
            }

            pending.RiotAccountId = resolved;
            pending.ResolvedAtUtc = clock.GetUtcNow().UtcDateTime;
        }
    }

    /// <summary>
    /// The tracked account answering to a Riot ID on one platform, not yet held by another row of this
    /// persona, most recently active first.
    /// </summary>
    private async Task<Guid?> ResolveAsync(
        Persona persona, string platform, string nameLower, string tagLower, CancellationToken ct)
    {
        var id = await db.RiotAccounts
            .AsNoTracking()
            .Where(a => a.PlatformId == platform
                        && a.GameName.ToLower() == nameLower
                        && a.TagLine != null
                        && a.TagLine.ToLower() == tagLower)
            .OrderByDescending(a => a.LastMatchIngestAtUtc ?? a.UpdatedAtUtc)
            .ThenBy(a => a.Id)
            .Select(a => (Guid?)a.Id)
            .FirstOrDefaultAsync(ct);

        return id is not null && persona.Accounts.Any(a => a.RiotAccountId == id) ? null : id;
    }

    private static string UnlinkedStatus(string platform) =>
        SeedRequestService.IsTrackedPlatform(platform) ? AccountStatus.Pending : AccountStatus.Untracked;

    /// <summary>The other persona holding the tracked account, or null when none does.</summary>
    private Task<Guid?> HolderAsync(Persona persona, Guid accountId, CancellationToken ct) =>
        db.PersonaAccounts
            .AsNoTracking()
            .Where(a => a.RiotAccountId == accountId && a.PersonaId != persona.Id)
            .Select(a => (Guid?)a.PersonaId)
            .FirstOrDefaultAsync(ct);

    internal static class AccountStatus
    {
        public const string Linked = "linked";
        public const string Pending = "pending";
        public const string Untracked = "untracked";
        public const string Seeded = "seeded";
        public const string Conflict = "conflict";
        public const string Excluded = "excluded";
        public const string Invalid = "invalid";
    }
}
