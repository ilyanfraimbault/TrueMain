using Observability.Logging;

namespace TrueMain.Services.Personas.Editing;

/// <summary>
/// The audit trail of the operator's edits of known players, one event per action, like
/// <c>resolve_persona_conflict</c>. Best effort: the edit is already committed when it is recorded,
/// so a Mongo outage logs a warning instead of failing the request.
/// </summary>
public sealed class PersonaAudit(IAuditLog auditLog, ILogger<PersonaAudit> logger)
{
    public Task RecordAsync(
        string action, Guid personaId, string slug, Dictionary<string, string> metadata, CancellationToken ct) =>
        RecordAsync(action, personaId, slug, metadata, AuditActors.Operator, ct);

    /// <summary>The same, under <paramref name="actor"/>: <c>auto</c> for the same-name merges.</summary>
    public Task RecordAsync(
        string action, Guid personaId, string slug, Dictionary<string, string> metadata, string actor, CancellationToken ct)
    {
        metadata["slug"] = slug;
        return auditLog.TryRecordAsync(
            new AuditEntry(
                action,
                actor,
                AuditTargets.Persona,
                personaId.ToString(),
                metadata),
            logger,
            ct);
    }
}
