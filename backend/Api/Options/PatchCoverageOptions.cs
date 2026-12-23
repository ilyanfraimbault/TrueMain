using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Sizes and the one judgement call behind the admin patch-coverage view, bound from
/// <c>PatchCoverage:*</c>.
/// <para>
/// The games floor is not here: it is <c>ChampionsList:MinSampleGames</c>, read from
/// <see cref="ChampionsListOptions"/>, so the page can never report on a bar nobody enforces.
/// </para>
/// </summary>
public sealed class PatchCoverageOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "PatchCoverage";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// How many patches the view covers, newest first. Older patches are frozen by design, so listing
    /// more adds rows nothing can act on.
    /// </summary>
    public int PatchCount { get; set; } = 4;

    /// <summary>
    /// How many below-floor <c>(champion, lane)</c> lines to name per patch. A display cap bounding the
    /// payload: the full count travels alongside.
    /// </summary>
    public int ThinLineLimit { get; set; } = 40;

    /// <summary>
    /// Share of the comparable patches' median that a patch's past-the-floor line count must reach to
    /// read as servable.
    /// <para>
    /// A ratio because the honest bar moves with the corpus: a fixed line count would read green
    /// forever in production and red forever on preprod. The median excludes the newest patch, which
    /// is still filling, as the patch-volume detector does.
    /// </para>
    /// </summary>
    public double ServableLinesRatio { get; set; } = 0.6;

    /// <summary>
    /// The fallback bar when there is no comparable patch to take a median from (a database holding a
    /// single patch, preprod's normal state). Crude, so only ever the fallback.
    /// </summary>
    public long ServableLinesMinimum { get; set; } = 100;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (PatchCount <= 0)
        {
            yield return new ValidationResult("PatchCoverage:PatchCount must be greater than 0.");
        }

        if (ThinLineLimit <= 0)
        {
            yield return new ValidationResult("PatchCoverage:ThinLineLimit must be greater than 0.");
        }

        if (ServableLinesRatio is <= 0 or > 1)
        {
            yield return new ValidationResult("PatchCoverage:ServableLinesRatio must be in (0, 1].");
        }

        if (ServableLinesMinimum < 0)
        {
            yield return new ValidationResult("PatchCoverage:ServableLinesMinimum must be >= 0.");
        }
    }
}
