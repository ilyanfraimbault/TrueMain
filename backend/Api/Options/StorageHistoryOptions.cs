using System.ComponentModel.DataAnnotations;
using Observability.Configuration;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Knobs for the admin storage-growth panel, bound from <c>StorageHistory:*</c> so the disk
/// capacity can be corrected after a volume resize without a redeploy.
/// </summary>
public sealed class StorageHistoryOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "StorageHistory";

    static string IApiOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(StorageHistoryOptions),
        Title = "Storage history",
        Description =
            "Knobs for the /database storage-growth panel: the volume's real capacity, the "
            + "fill levels the forecast projects a crossing date for, and how much history "
            + "it fits against.",
        Notices =
        [
            new EffectiveConfigurationNotice(
                nameof(DiskCapacityBytes),
                UnsetCondition.ZeroOrNegative,
                "The /database disk-capacity forecast renders its absent state: growth and "
                + "the daily rate still chart, but no threshold-crossing date is projected (#925).")
        ]
    };

    /// <summary>
    /// Size of the volume Postgres lives on. The database cannot report its disk size
    /// (<c>pg_database_size</c> is what it uses), so the capacity is configured. At 0 the panel still
    /// charts growth but offers no threshold forecast: one against a made-up capacity would be worse
    /// than none.
    /// </summary>
    public long DiskCapacityBytes { get; set; }

    /// <summary>
    /// Fill levels, as percentages of <see cref="DiskCapacityBytes"/>, the forecast projects a
    /// crossing date for: 80% is "plan something", 90% is "do it now", 100% is a full disk.
    /// </summary>
    public double[] ThresholdPercents { get; set; } = [80, 90, 100];

    /// <summary>
    /// Days of history the panel reads and fits by default: long enough for the trend to survive a
    /// patch cycle's ingestion bump, short enough that an old volume resize does not drag the line.
    /// </summary>
    public int DefaultWindowDays { get; set; } = 90;

    /// <summary>
    /// How many tables get their own series, largest first. The rest still count in the totals, just
    /// not charted individually.
    /// </summary>
    public int TopTables { get; set; } = 10;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (DiskCapacityBytes < 0)
        {
            yield return new ValidationResult("StorageHistory:DiskCapacityBytes must be >= 0.");
        }

        if (DefaultWindowDays <= 0)
        {
            yield return new ValidationResult("StorageHistory:DefaultWindowDays must be greater than 0.");
        }

        if (TopTables <= 0)
        {
            yield return new ValidationResult("StorageHistory:TopTables must be greater than 0.");
        }

        if (!ThresholdPercents.All(percent => percent is > 0 and <= 100))
        {
            yield return new ValidationResult("StorageHistory:ThresholdPercents must each be in (0, 100].");
        }
    }
}
