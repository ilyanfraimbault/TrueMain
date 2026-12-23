using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

/// <summary>
/// Sizes the candidate intake to what the match-ingest claim can absorb:
/// <c>MatchIngestion:BatchSize x (1 - MatchIngestion:EstablishedMainShare)</c> new accounts per cycle.
/// Stages sized above it only grow a queue whose head never moves, rewritten by scores nobody reads
/// before they go stale.
///
/// <para>
/// These knobs do not replace the existing ones: <c>Scoring:TopNPerPlatform</c> stays the explicit
/// ceiling and this adds the dynamic cap underneath it, so a stage can still be clamped by hand.
/// </para>
/// </summary>
public class IntakeOptions : IIngestorOptions
{
    public const string SectionName = "Intake";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(IntakeOptions),
        Title = "Intake sizing",
        Description =
            "Sizes the candidate funnel to what the match-ingest claim can absorb: the "
            + "headroom the promotion queue may carry ahead of the claim, the per-platform "
            + "queue-depth cap and the batches retention demotes it with, and how far the "
            + "established-main share swings with the coverage deficit."
    };

    /// <summary>
    /// How many cycles of claim capacity the queue may hold ahead of itself. The per-platform promotion cap
    /// is <c>claim capacity x this / platform count</c>: enough that a cycle is never starved by a platform
    /// whose scored pool is short.
    /// </summary>
    [Range(0d, 100d, MinimumIsExclusive = true)]
    public double PromotionHeadroomFactor { get; set; } = 3;

    /// <summary>
    /// Floor under the derived promotion cap. The derivation collapses towards zero on a small
    /// claim batch (a preprod-sized configuration, or an operator temporarily shrinking
    /// <c>MatchIngestion:BatchSize</c>), and a promotion of zero would stall the funnel
    /// entirely rather than merely slow it. The floor never raises the cap above
    /// <c>Scoring:TopNPerPlatform</c>, which stays the hard ceiling.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MinPromotionPerPlatform { get; set; } = 25;

    /// <summary>
    /// Queue-depth cap per platform. Above it, retention demotes the lowest-scored excess <c>Queued</c>
    /// candidates back to <c>Scored</c>, never deletes them: a demoted candidate can be promoted again, and
    /// the row is the only record the player was ever seen. <c>0</c> disables the drain.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxQueuedPerPlatform { get; set; } = 5000;

    /// <summary>
    /// Rows demoted per <c>ExecuteUpdate</c> statement. Small so draining a large backlog cannot blow the
    /// command timeout, the same incremental-progress reasoning as the retention delete batches.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int QueueDepthDemotionBatchSize { get; set; } = 5000;

    /// <summary>
    /// Statements per platform per retention run. Bounds how much of the backlog one run
    /// drains, so the drain is spread over cycles instead of monopolising a run:
    /// <c>QueueDepthDemotionBatchSize x this</c> rows per platform per run.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxDemotionBatchesPerRun { get; set; } = 4;

    /// <summary>
    /// How far the claim's <c>MatchIngestion:EstablishedMainShare</c> may swing either side of its configured
    /// value with the coverage deficit. The configured value is the midpoint: a fully covered mix shifts up
    /// by this much (depth over breadth), one far below target shifts down (breadth first). <c>0</c> keeps
    /// the share fixed.
    /// </summary>
    [Range(0d, 1d)]
    public double EstablishedMainShareSwing { get; set; } = 0.2;
}
