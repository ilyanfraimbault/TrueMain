using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Thresholds for the operator cockpit, bound from <c>PipelineHealth:*</c>.
/// <para>
/// Only two knobs: every signal that has its own panel is judged by that panel's thresholds
/// (<c>DataQualityDetectors:*</c>, <c>StorageHistory:*</c>). A knob here lets the cockpit disagree
/// with the page a tile links to, so it needs a reason.
/// </para>
/// </summary>
public sealed class PipelineHealthOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "PipelineHealth";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Days until the nearest projected disk-fill crossing at which the tile turns amber.
    /// <c>StorageHistory:ThresholdPercents</c> says which fill levels get a date, not when a date is
    /// close enough to act on.
    /// </summary>
    public double DiskForecastAmberDays { get; set; } = 90;

    /// <summary>
    /// Days until the nearest projected crossing at which the tile turns red. Set either
    /// level to 0 or less to disable it.
    /// </summary>
    public double DiskForecastRedDays { get; set; } = 30;

    /// <summary>
    /// Days of ingestion the region-balance panel totals and charts per platform. Not a threshold: the
    /// panel judges nothing.
    /// </summary>
    public int RegionBalanceWindowDays { get; set; } = 14;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        // Only enforced when both levels are enabled, so "amber off, red on" stays valid.
        if (DiskForecastAmberDays > 0 && DiskForecastRedDays > 0 && DiskForecastAmberDays < DiskForecastRedDays)
        {
            yield return new ValidationResult("PipelineHealth:DiskForecastAmberDays must be >= DiskForecastRedDays (amber fires first).");
        }
    }
}
