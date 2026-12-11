using Data;
using Data.Entities;
using Data.Logging.Mongo;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;
using TrueMain.Requests.Ops;

namespace TrueMain.Services.Personas.Conflicts;

public interface IPersonaConflictBulkResolutionService
{
    /// <summary>
    /// Merges each previewed conflict that still qualifies into its older known player, one at a
    /// time through the single resolution (so each is audited like one), and reports every id.
    /// </summary>
    Task<CommandOutcome<PersonaConflictBulkResolveResponse>> ResolveAsync(PersonaConflictBulkResolveRequest request, CancellationToken ct);
}

/// <summary>
/// The bulk side of the conflict queue (#2295). The operator confirms an explicit list; each id is
/// checked again here — still open, still free of a differing channel, still at the floor — because
/// the links may have moved since the preview. A conflict with a differing channel is never merged
/// in bulk, whatever its score.
/// </summary>
public sealed class PersonaConflictBulkResolutionService(
    TrueMainDbContext db,
    IPersonaConflictResolutionService resolution) : IPersonaConflictBulkResolutionService
{
    public async Task<CommandOutcome<PersonaConflictBulkResolveResponse>> ResolveAsync(PersonaConflictBulkResolveRequest request, CancellationToken ct)
    {
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return CommandOutcome.Invalid("ids must name at least one conflict.");
        }

        if (ids.Count > PersonaConflictBulk.BatchLimit)
        {
            return CommandOutcome.Invalid(
                $"ids holds {ids.Count} conflicts; at most {PersonaConflictBulk.BatchLimit} per bulk resolution.");
        }

        if (request.MinScore is not { } floor || floor < PersonaConflictBulk.MinimumFloor)
        {
            return CommandOutcome.Invalid(
                $"minScore must be at least {PersonaConflictBulk.MinimumFloor} (one shared social channel).");
        }

        var outcomes = new List<PersonaConflictBulkOutcomeReadModel>(ids.Count);
        foreach (var id in ids)
        {
            outcomes.Add(await ResolveOneAsync(id, floor, ct));
        }

        var resolved = outcomes.Count(o => o.Resolution is not null);
        return CommandOutcome.Ok(new PersonaConflictBulkResolveResponse
        {
            Resolved = resolved,
            Skipped = outcomes.Count - resolved,
            Outcomes = outcomes,
        });
    }

    private async Task<PersonaConflictBulkOutcomeReadModel> ResolveOneAsync(Guid id, int floor, CancellationToken ct)
    {
        // Read fresh: an earlier merge of this batch may have settled this one or folded one of its personas.
        var conflict = await db.PersonaAccountConflicts
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.Status,
                c.ClaimantPersonaId,
                ClaimantCreatedAtUtc = c.Claimant!.CreatedAtUtc,
                c.OwnerPersonaId,
                OwnerCreatedAtUtc = c.Owner!.CreatedAtUtc,
            })
            .FirstOrDefaultAsync(ct);
        if (conflict is null)
        {
            return Skipped(id, PersonaConflictBulkSkipReason.NotFound);
        }

        if (conflict.Status != PersonaConflictStatus.Open)
        {
            return Skipped(id, PersonaConflictBulkSkipReason.NotOpen);
        }

        var evidence = (await PersonaConflictBulk.EvidenceAsync(
            db, [(id, conflict.ClaimantPersonaId, conflict.OwnerPersonaId)], ct))[id];
        if (evidence.DifferingSocial.Count > 0)
        {
            return Skipped(id, PersonaConflictBulkSkipReason.DifferingChannel);
        }

        if (!PersonaConflictBulk.IsEligible(evidence, floor))
        {
            return Skipped(id, PersonaConflictBulkSkipReason.BelowFloor);
        }

        var keepClaimant = PersonaConflictBulk.KeepClaimant(
            conflict.ClaimantCreatedAtUtc, conflict.ClaimantPersonaId, conflict.OwnerCreatedAtUtc, conflict.OwnerPersonaId);
        var outcome = await resolution.ResolveAsync(
            id,
            new PersonaConflictResolveRequest { Action = PersonaConflictAction.Merge, Keep = keepClaimant ? PersonaConflictSide.Claimant : PersonaConflictSide.Owner },
            AuditActors.Operator,
            ct);
        return outcome.Status switch
        {
            CommandStatus.Ok => new PersonaConflictBulkOutcomeReadModel
            {
                Id = id,
                Status = PersonaConflictBulkStatus.Resolved,
                Resolution = outcome.Value,
            },
            CommandStatus.NotFound => Skipped(id, PersonaConflictBulkSkipReason.NotFound),
            _ => Skipped(id, PersonaConflictBulkSkipReason.Changed),
        };
    }

    private static PersonaConflictBulkOutcomeReadModel Skipped(Guid id, PersonaConflictBulkSkipReason reason) =>
        new() { Id = id, Status = PersonaConflictBulkStatus.Skipped, Reason = reason };
}
