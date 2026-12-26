using System.Text.RegularExpressions;
using Data;
using Data.Configurations;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;
using TrueMain.RequestLogging;
using TrueMain.Requests.Ops;
using TrueMain.Services.Personas.Conflicts;
using TrueMain.Services.Personas.Merging;

namespace TrueMain.Services.Personas.Editing;

/// <summary>
/// Write side of <c>POST /ops/personas/batch</c>: one known player at a time, keyed on its slug.
/// </summary>
/// <remarks>
/// <para>
/// It only adds: links and accounts a source stops listing are kept, since a scraper missing a
/// page must not unlink anyone. It never moves an account another persona holds: that is recorded
/// as a conflict for an operator. Operator decisions hold against later runs: a lost claim answers
/// <c>excluded</c>, a merged persona's slug folds into the kept one, an unlinked account is an
/// exclusion, a removed link is skipped, an operator-set name is kept, and a removed persona
/// answers <c>removed</c> with nothing written.
/// </para>
/// <para>
/// Each Riot ID resolves against the tracked accounts on its platform with
/// <c>TruemainAccountResolver</c>'s rule. An untracked one is stored as published and optionally
/// queued through the seed intake; every upsert retries the persona's unresolved accounts, so the
/// next run links what the seed brought in.
/// </para>
/// </remarks>
public sealed partial class PersonaUpsertService(
    TrueMainDbContext db,
    PersonaAccountLinker accounts,
    PersonaConflictRecorder conflicts,
    IPersonaAutoMergeService autoMerge,
    ILogger<PersonaUpsertService> logger,
    TimeProvider clock)
{
    /// <summary>Upserts every entry in order, one result each, and reports the batch once.</summary>
    public async Task<IReadOnlyList<PersonaUpsertResult>> UpsertBatchAsync(
        IReadOnlyList<PersonaUpsertEntry> entries, CancellationToken ct)
    {
        var results = new List<PersonaUpsertResult>(entries.Count);
        foreach (var entry in entries)
        {
            results.Add(await UpsertAsync(entry, ct));
        }

        // One line per batch, not per account: a batch can list many accounts on platforms the pipeline
        // does not ingest.
        var untracked = results
            .SelectMany(r => r.Accounts)
            .Where(a => a.Status == PersonaAccountLinker.AccountStatus.Untracked)
            .GroupBy(a => a.PlatformId, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key}={g.Count()}")
            .ToList();
        if (untracked.Count > 0)
        {
            logger.LogInformation(
                "Persona batch of {Personas}: {Accounts} account(s) on untracked platforms stored without seeding ({Platforms}).",
                results.Count,
                results.Sum(r => r.Accounts.Count(a => a.Status == PersonaAccountLinker.AccountStatus.Untracked)),
                string.Join(", ", untracked));
        }

        // Every batch, not only one that raised a conflict: a link it brought may be another persona's
        // channel, which no account status shows.
        await MergeHomonymConflictsAsync(ct);

        return results;
    }

    /// <summary>
    /// Two same-name personas in conflict, or two listing one social channel, are one person published
    /// twice: settled at once rather than queued. Best effort: the batch is written, and what fails
    /// stays in the queue.
    /// </summary>
    private async Task MergeHomonymConflictsAsync(CancellationToken ct)
    {
        try
        {
            await autoMerge.MergeHomonymConflictsAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException or InvalidOperationException)
        {
            logger.LogWarning(ex, "The same-name conflict sweep failed after a persona batch; the conflicts stay open.");
        }
    }

    public async Task<PersonaUpsertResult> UpsertAsync(PersonaUpsertEntry entry, CancellationToken ct)
    {
        var slug = entry.Slug?.Trim() ?? string.Empty;
        var displayName = entry.DisplayName?.Trim() ?? string.Empty;
        var error = Validate(slug, displayName, entry.Source, out var source);
        if (error is not null)
        {
            return new PersonaUpsertResult { Slug = slug, Error = error };
        }

        var persona = await LoadAsync(p => p.Slug == slug, ct);
        var mergedInto = default(string);
        if (persona?.MergedIntoPersonaId is { } keptId)
        {
            // Merged by an operator: the source keeps sending the old slug, which now feeds the kept persona,
            // under its own name.
            persona = await LoadAsync(p => p.Id == keptId, ct);
            mergedInto = persona?.Slug;
        }

        if (persona?.RemovedAtUtc is not null)
        {
            // Removed by an operator: the decision holds, nothing is written.
            return new PersonaUpsertResult { Slug = slug, Removed = true };
        }

        var created = persona is null;
        if (persona is null)
        {
            persona = new Persona { Slug = slug, DisplayName = displayName, Source = source };
            db.Personas.Add(persona);
        }
        else if (mergedInto is null && !persona.DisplayNameLocked)
        {
            persona.DisplayName = displayName;
        }

        HashSet<string> removedLinks = created ? [] : await conflicts.LoadLinkExclusionsAsync(persona, ct);
        MergeLinks(persona, entry.Links ?? [], source, removedLinks);

        var exclusions = await conflicts.LoadExclusionsAsync(persona, ct);
        var pendingBefore = persona.Accounts.Where(a => a.RiotAccountId is null).ToList();
        var results = new List<PersonaAccountUpsertResult>();
        foreach (var account in entry.Accounts ?? [])
        {
            results.Add(await accounts.MergeAccountAsync(persona, account, source, entry.SeedMissing, exclusions, ct));
        }

        await accounts.ResolvePendingAsync(persona, pendingBefore, exclusions, ct);

        // The sitemap advertises this stamp as `lastmod`: scrapers resend every persona periodically, so
        // it moves only when the page does, or a crawler learns to ignore the field.
        if (!created && PageChanged(persona))
        {
            persona.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // A unique index caught a concurrent writer claiming the same slug, Riot ID or account. Drop this
            // persona's pending changes so the rest of the batch writes; the next run retries it.
            db.ChangeTracker.Clear();
            logger.LogWarning(ex, "Persona {Slug} was not written: a concurrent write conflicted.", LogValue.SingleLine(slug));
            return new PersonaUpsertResult { Slug = slug, Error = "conflicting concurrent write; retry." };
        }

        logger.LogInformation(
            "Persona {Slug} {Outcome} from {Source}: {Accounts} accounts, {Linked} linked, {Conflicts} in conflict.",
            LogValue.SingleLine(slug),
            created ? "created" : mergedInto is null ? "updated" : $"folded into {mergedInto}",
            source,
            results.Count,
            results.Count(r => r.Status == PersonaAccountLinker.AccountStatus.Linked),
            results.Count(r => r.Status == PersonaAccountLinker.AccountStatus.Conflict));

        return new PersonaUpsertResult { Slug = slug, Created = created, MergedInto = mergedInto, Accounts = results };
    }

    /// <summary>Whether this upsert changed what <c>/players/{slug}</c> shows: the name, a link or an account.</summary>
    private bool PageChanged(Persona persona)
    {
        db.ChangeTracker.DetectChanges();
        return db.Entry(persona).State != EntityState.Unchanged
            || persona.Links.Any(l => db.Entry(l).State != EntityState.Unchanged)
            || persona.Accounts.Any(a => db.Entry(a).State != EntityState.Unchanged);
    }

    private Task<Persona?> LoadAsync(System.Linq.Expressions.Expression<Func<Persona, bool>> match, CancellationToken ct) =>
        db.Personas
            .Include(p => p.Links)
            .Include(p => p.Accounts)
            .AsSplitQuery()
            .FirstOrDefaultAsync(match, ct);

    /// <summary>Why an entry cannot be written as a persona at all, or null when it can.</summary>
    internal static string? Validate(string slug, string displayName, string? sourceRaw, out PersonaSource source)
    {
        source = default;
        if (slug.Length is 0 or > PersonaConfiguration.SlugMaxLength || !SlugPattern().IsMatch(slug))
        {
            return "slug must be 1-64 characters of lowercase kebab case ([a-z0-9-]).";
        }

        if (displayName.Length is 0 or > PersonaConfiguration.DisplayNameMaxLength)
        {
            return "displayName is required and at most 64 characters.";
        }

        return Enum.TryParse(sourceRaw?.Trim(), ignoreCase: true, out source) && Enum.IsDefined(source)
            ? null
            : $"source '{sourceRaw}' is not one of {string.Join(", ", Enum.GetNames<PersonaSource>())}.";
    }

    private void MergeLinks(
        Persona persona, IReadOnlyList<PersonaLinkEntry> links, PersonaSource source, HashSet<string> removedLinks)
    {
        foreach (var link in links)
        {
            if (!Enum.TryParse<PersonaLinkKind>(link.Kind?.Trim(), ignoreCase: true, out var kind)
                || !Enum.IsDefined(kind)
                || NormaliseUrl(link.Url) is not { } url)
            {
                logger.LogWarning(
                    "Persona {Slug}: skipped malformed link {Kind} {Url}.",
                    LogValue.SingleLine(persona.Slug),
                    LogValue.SingleLine(link.Kind),
                    LogValue.SingleLine(link.Url));
                continue;
            }

            // A link an operator removed stays removed.
            if (removedLinks.Contains(url.ToLowerInvariant())
                || persona.Links.Any(existing => string.Equals(existing.Url, url, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            persona.Links.Add(new PersonaLink { Kind = kind, Url = url, Source = source });
            persona.PictureRefreshAtUtc = null;
        }
    }

    /// <summary>An absolute http(s) URL without a trailing slash, or null when it is not one.</summary>
    internal static string? NormaliseUrl(string? raw)
    {
        if (!Uri.TryCreate(raw?.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        var url = uri.GetLeftPart(UriPartial.Query).TrimEnd('/');
        return url.Length <= PersonaLinkConfiguration.UrlMaxLength ? url : null;
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}
