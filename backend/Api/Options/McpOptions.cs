using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// The read-only MCP endpoint Claude sessions query (<c>/internal/mcp</c>), bound from <c>Mcp:*</c>.
/// </summary>
/// <remarks>
/// Off unless a key is set. Once on, both stores need a connection string of their own, with a
/// read-only role: the endpoint runs caller-written queries, so it must never borrow the API's
/// credentials.
/// </remarks>
public sealed class McpOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "Mcp";

    static string IApiOptions.Section => SectionName;

    public const int MinimumKeyLength = 32;

    public string? ApiKey { get; set; }

    public string? PostgresConnectionString { get; set; }

    public string? MongoConnectionString { get; set; }

    [Required]
    public string MongoDatabase { get; set; } = "truemain_logs";

    /// <summary>Where the API reaches itself for the allowlisted <c>/ops</c> reads.</summary>
    [Required]
    public Uri OpsBaseUrl { get; set; } = new("http://127.0.0.1:8080");

    [Range(1, 60)]
    public int TimeoutSeconds { get; set; } = 30;

    [Range(1, 5000)]
    public int MaxRows { get; set; } = 500;

    [Range(1_000, 1_000_000)]
    public int MaxCharacters { get; set; } = 100_000;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (!IsEnabled)
        {
            yield break;
        }

        if (ApiKey!.Length < MinimumKeyLength)
        {
            yield return new ValidationResult($"Mcp:ApiKey must be at least {MinimumKeyLength} characters when set; "
                + "leave it empty to turn the endpoint off.");
        }

        if (string.IsNullOrWhiteSpace(PostgresConnectionString) || string.IsNullOrWhiteSpace(MongoConnectionString))
        {
            yield return new ValidationResult("Mcp:PostgresConnectionString and Mcp:MongoConnectionString are "
                + "required when Mcp:ApiKey is set, each with a read-only role.");
        }
    }
}
