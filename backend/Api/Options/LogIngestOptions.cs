using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// The key the frontends present to <c>POST /internal/logs</c>, bound from <c>LogIngest:*</c>.
/// </summary>
/// <remarks>
/// <para>
/// A key of its own rather than the ops key: the public site's server is the most exposed process
/// in the stack, and it only needs to write its own errors.
/// </para>
/// <para>
/// Optional: unset turns ingestion off (every call refused), so an environment without a key still
/// boots. When set, it must be long enough to be a secret.
/// </para>
/// </remarks>
public sealed class LogIngestOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "LogIngest";

    static string IApiOptions.Section => SectionName;

    public const int MinimumKeyLength = 32;

    public string? ApiKey { get; set; }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (IsEnabled && ApiKey!.Length < MinimumKeyLength)
        {
            yield return new ValidationResult($"LogIngest:ApiKey must be at least {MinimumKeyLength} characters when set; "
                + "leave it empty to turn log ingestion off.");
        }
    }
}
