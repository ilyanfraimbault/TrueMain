using Data;
using Data.Entities;
using Data.Logging.Mongo;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;
using TrueMain.Requests.Ops;
using TrueMain.Services.Personas.Editing;
using TrueMain.Services.Personas.Merging;

namespace TrueMain.Services.Personas.Homonyms;

public interface IPersonaHomonymService
{
    /// <summary>Merges known players the operator recognised as one person into the one kept, in one transaction.</summary>
    Task<CommandOutcome<PersonaHomonymMergeResponse>> MergeAsync(PersonaHomonymMergeRequest request, CancellationToken ct);

    /// <summary>The same, audited under <paramref name="actor"/>: <c>auto</c> for the channel merge (#2286).</summary>
    Task<CommandOutcome<PersonaHomonymMergeResponse>> MergeAsync(
        PersonaHomonymMergeRequest request, string actor, CancellationToken ct);

    /// <summary>Marks every pair among the given known players as different people.</summary>
    Task<CommandOutcome<PersonaHomonymDistinctResponse>> MarkDistinctAsync(
        PersonaHomonymDistinctRequest request, CancellationToken ct);
}

/// <summary>
/// The operator's side of the homonyms queue (#2271): same-name known players are either one person
/// — merged with <see cref="PersonaMerger"/>, like a conflict's merge — or different people, which
/// <c>persona_distinct_pairs</c> remembers so the queue does not ask again. Both are audited.
/// </summary>
public sealed class PersonaHomonymService(TrueMainDbContext db, PersonaMerger merger, PersonaAudit audit)
    : IPersonaHomonymService
{
    /// <summary>More than any group the queue shows; a guard against a runaway request.</summary>
    public const int MaxPersonas = 20;

    public Task<CommandOutcome<PersonaHomonymMergeResponse>> MergeAsync(
        PersonaHomonymMergeRequest request, CancellationToken ct) =>
        MergeAsync(request, AuditActors.Operator, ct);

    public async Task<CommandOutcome<PersonaHomonymMergeResponse>> MergeAsync(
        PersonaHomonymMergeRequest request, string actor, CancellationToken ct)
    {
        var mergeIds = (request.MergeIds ?? []).Distinct().ToList();
        if (request.KeepId is not { } keepId || mergeIds.Count is 0 or > MaxPersonas || mergeIds.Contains(keepId))
        {
            return CommandOutcome.Invalid($"keepId and 1-{MaxPersonas} mergeIds other than it are required.");
        }

        var strategy = db.Database.CreateExecutionStrategy();
        var outcome = await strategy.ExecuteAsync(
            async token =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(token);
                var slugs = await LiveSlugsAsync([keepId, .. mergeIds], token);
                if (slugs is null)
                {
                    return NotLive();
                }

                var alsoResolved = 0;
                foreach (var mergedId in mergeIds)
                {
                    alsoResolved += await merger.MergeAsync(keepId, mergedId, null, token) ?? 0;
                }

                await db.SaveChangesAsync(token);
                await tx.CommitAsync(token);
                return CommandOutcome.Ok(new PersonaHomonymMergeResponse
                {
                    KeptSlug = slugs[keepId],
                    MergedSlugs = mergeIds.Select(id => slugs[id]).ToList(),
                    AlsoResolved = alsoResolved,
                });
            },
            ct);

        if (outcome.Value is { } merged)
        {
            await audit.RecordAsync(
                AuditActions.MergePersonas, keepId, merged.KeptSlug, new() { ["merged"] = string.Join(",", merged.MergedSlugs) }, actor, ct);
        }

        return outcome;
    }

    public async Task<CommandOutcome<PersonaHomonymDistinctResponse>> MarkDistinctAsync(
        PersonaHomonymDistinctRequest request, CancellationToken ct)
    {
        var ids = (request.PersonaIds ?? []).Distinct().ToList();
        if (ids.Count is < 2 or > MaxPersonas)
        {
            return CommandOutcome.Invalid($"personaIds must hold 2-{MaxPersonas} distinct known players.");
        }

        if (await LiveSlugsAsync(ids, ct) is not { } slugs)
        {
            return NotLive();
        }

        var existing = await db.PersonaDistinctPairs
            .AsNoTracking()
            .Where(p => ids.Contains(p.PersonaId) && ids.Contains(p.OtherPersonaId))
            .Select(p => new { p.PersonaId, p.OtherPersonaId })
            .ToListAsync(ct);
        var marked = 0;
        for (var i = 0; i < ids.Count; i++)
        {
            for (var j = i + 1; j < ids.Count; j++)
            {
                var (low, high) = PersonaHomonyms.Ordered(ids[i], ids[j]);
                if (!existing.Any(p => p.PersonaId == low && p.OtherPersonaId == high))
                {
                    db.PersonaDistinctPairs.Add(new PersonaDistinctPair { PersonaId = low, OtherPersonaId = high });
                    marked++;
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent request marked one of these pairs first: the decision is the same.
            db.ChangeTracker.Clear();
            return CommandOutcome.Conflict("These known players changed meanwhile; reload them.");
        }

        await audit.RecordAsync(
            AuditActions.MarkPersonasDistinct, ids[0], slugs[ids[0]], new() { ["others"] = string.Join(",", ids.Skip(1).Select(id => slugs[id])) }, ct);
        return CommandOutcome.Ok(new PersonaHomonymDistinctResponse { Marked = marked });
    }

    /// <summary>The slug of each persona, or null unless every one is live.</summary>
    private async Task<Dictionary<Guid, string>?> LiveSlugsAsync(List<Guid> ids, CancellationToken ct)
    {
        var live = await db.Personas
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.MergedIntoPersonaId == null && p.RemovedAtUtc == null)
            .Select(p => new { p.Id, p.Slug })
            .ToDictionaryAsync(p => p.Id, p => p.Slug, ct);
        return live.Count == ids.Count ? live : null;
    }

    private static CommandFailure NotLive() =>
        CommandOutcome.Conflict("A known player is unknown, or was merged or removed meanwhile; reload the group.");
}
