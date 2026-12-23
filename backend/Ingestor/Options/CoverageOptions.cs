using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

public class CoverageOptions : IIngestorOptions
{
    public const string SectionName = "Coverage";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(CoverageOptions),
        Title = "Coverage",
        Description =
            "The active mains per champion per region the pipeline aims for. Its distance from "
            + "this target is the coverage deficit that splits each match-ingest claim across "
            + "regions, and the health cockpit's region-balance panel reads it from here."
    };

    /// <summary>
    /// Target number of active mains per champion <em>per region</em>. Drives the shared scarcity signal:
    /// champions below this target get a scoring bonus (A) and a relaxed IsMain threshold (C), regions below it
    /// get a larger share of the claim batch and a larger share of it spent on breadth.
    ///
    /// <para>
    /// A product decision (the variety of mains wanted behind a champion's stats in each region), not a tuning
    /// knob derived from throughput. It must stay above what regions already reach: a target every region
    /// satisfies leaves the deficit at ~0 everywhere, pins the claim's adaptive share at its depth extreme and
    /// stops breadth.
    /// </para>
    /// </summary>
    [Range(1, int.MaxValue)]
    public int TargetMainsPerChampion { get; set; } = 50;
}
