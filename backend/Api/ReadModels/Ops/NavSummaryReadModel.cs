namespace TrueMain.ReadModels.Ops;

/// <summary>
/// What the admin sidebar flags on its entries: the queues waiting for the operator and the
/// cockpit's verdict, so a pending triage or a red pipeline shows without opening each page.
/// </summary>
public sealed record NavSummaryReadModel
{
    /// <summary>Open known-player account conflicts: the conflict queue's open total.</summary>
    public long OpenConflicts { get; init; }

    /// <summary>Homonym groups still holding a pair nobody merged or marked: the homonyms queue's total.</summary>
    public long HomonymGroups { get; init; }

    /// <summary>When the two counts were taken; they are cached a few seconds.</summary>
    public DateTime CountedAtUtc { get; init; }

    /// <summary>
    /// The cockpit verdict as the warm pipeline-health payload holds it; <c>unknown</c> as well
    /// when no recent evaluation is held, since this read never runs one.
    /// </summary>
    public DetectorStatus HealthStatus { get; init; }

    /// <summary>
    /// When that verdict was evaluated; null when no recent evaluation is held, which separates a
    /// measured <c>unknown</c> from an unmeasured one.
    /// </summary>
    public DateTime? HealthEvaluatedAtUtc { get; init; }
}
