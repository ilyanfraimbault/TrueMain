using System.ComponentModel.DataAnnotations;

namespace Ingestor.Options;

/// <summary>
/// Options for the ManualSeedProcess (the "seed by Riot ID" intake, #409).
/// <see cref="TopChampionsPerAccount"/> and <see cref="MaxLastPlayDays"/> shape
/// the mastery-derived main candidates exactly like Discovery does; their
/// defaults mirror <see cref="DiscoveryOptions"/> so a seeded account gets the
/// same candidate set a ladder-discovered one would.
/// </summary>
public class ManualSeedOptions : IIngestorOptions
{
    public const string SectionName = "ManualSeed";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Maximum number of Pending seed requests claimed per run.</summary>
    [Range(1, int.MaxValue)]
    public int BatchSize { get; set; } = 25;

    /// <summary>Top-N champions (by mastery points) considered as main candidates.</summary>
    [Range(1, int.MaxValue)]
    public int TopChampionsPerAccount { get; set; } = 10;

    /// <summary>
    /// Skip candidates last played more than this many days ago. 0 disables the
    /// recency filter — useful for a manual seed where an operator may want the
    /// account in regardless of how stale its mastery is.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxLastPlayDays { get; set; }
}
