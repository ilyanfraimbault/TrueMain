using Core.Lol.Identifiers;
using Data.Entities;
using Data.Logging.Mongo;
using Data.Ops.Mongo;
using TrueMain.RequestLogging;

namespace TrueMain.Services.Ops.Accounts;

/// <summary>
/// Write path for the "seed by Riot ID" intake, shared by the admin "add a main" panel and bulk
/// imports: validates the request and records, or de-duplicates, a <c>Pending</c> seed request.
/// </summary>
public interface ISeedRequestService
{
    Task<CommandOutcome<SeedRequestCreateResult>> CreateAsync(SeedRequestInput input, CancellationToken ct);
}

/// <summary>Raw request body for <c>POST /ops/accounts/seed</c>.</summary>
public sealed record SeedRequestInput(string? GameName, string? TagLine, string? PlatformId);

/// <summary>
/// A recorded seed request. <see cref="Id"/>/<see cref="Status"/> form the 202 body;
/// <see cref="Created"/> is false when an existing unprocessed request was returned instead
/// of a new row (idempotency), which the controller surfaces verbatim — still a 202.
/// </summary>
public sealed record SeedRequestCreateResult
{
    public Guid Id { get; init; }

    public SeedRequestStatus Status { get; init; }

    public bool Created { get; init; }
}

/// <summary>
/// Records a seed request. The API never calls Riot here: resolving the PUUID, upserting the
/// account and building its candidates is the Ingestor's ManualSeedProcess, which keeps
/// rate-limited Riot calls off a request thread. The idempotency lookup is a collation-backed
/// case-insensitive match in the Mongo admin store.
/// </summary>
public sealed class SeedRequestService(
    ISeedRequestStore store,
    IAuditLog auditLog,
    ILogger<SeedRequestService> logger,
    TimeProvider clock) : ISeedRequestService
{
    // The platforms the pipeline tracks (Discovery's default set). Requests elsewhere are still
    // accepted, since Riot can resolve them, but logged so an operator can spot a likely typo.
    private static readonly HashSet<string> TrackedPlatforms =
        new(StringComparer.Ordinal) { "EUW1", "KR", "NA1" };

    /// <summary>
    /// Whether the pipeline ingests <paramref name="platform"/> (a canonical platform id). A seed
    /// elsewhere still resolves, but its candidates are never claimed by match ingestion.
    /// </summary>
    internal static bool IsTrackedPlatform(string platform) => TrackedPlatforms.Contains(platform);

    public async Task<CommandOutcome<SeedRequestCreateResult>> CreateAsync(SeedRequestInput input, CancellationToken ct)
    {
        var gameName = input.GameName?.Trim();
        var tagLine = input.TagLine?.Trim()?.TrimStart('#');
        var platformRaw = input.PlatformId?.Trim();

        if (string.IsNullOrWhiteSpace(gameName))
        {
            return CommandOutcome.Invalid("gameName is required.");
        }

        if (string.IsNullOrWhiteSpace(tagLine))
        {
            return CommandOutcome.Invalid("tagLine is required.");
        }

        // A bad shard must never reach the Ingestor, which would throw on ToRegional().
        if (!PlatformId.TryParse(platformRaw, out var platformId))
        {
            return CommandOutcome.Invalid(
                $"platformId '{input.PlatformId}' is not a known platform route (e.g. EUW1, KR, NA1).");
        }

        var platform = platformId.Value;
        if (!TrackedPlatforms.Contains(platform))
        {
            logger.LogWarning(
                "Seed request for {GameName}#{TagLine} targets untracked platform {Platform}; accepting anyway.",
                LogValue.SingleLine(gameName),
                LogValue.SingleLine(tagLine),
                platform);
        }

        // An unprocessed request (Pending or Resolving) for the same Riot ID and platform is returned
        // rather than duplicated; name and tag match case-insensitively, as Riot IDs do.
        var existing = await store.FindUnprocessedByRiotIdAsync(gameName, tagLine, platform, ct);

        if (existing is not null)
        {
            return CommandOutcome.Ok(new SeedRequestCreateResult
            {
                Id = existing.Id,
                Status = existing.Status,
                Created = false
            });
        }

        var seedRequest = new SeedRequestDocument
        {
            Id = Guid.NewGuid(),
            GameName = gameName,
            TagLine = tagLine,
            PlatformId = platform,
            Status = SeedRequestStatus.Pending,
            RequestedAtUtc = clock.GetUtcNow().UtcDateTime
        };

        await store.InsertAsync(seedRequest, ct);

        // Audited only for a new request: an idempotent return is not a new operator action. Best effort,
        // after the insert: the seed request is the primary action and already persisted, so an audit
        // failure logs a Warning instead of failing a request a retry would only return idempotently.
        await auditLog.TryRecordAsync(
            new AuditEntry(
                AuditActions.SeedAccount,
                AuditActors.Operator,
                AuditTargets.SeedRequest,
                seedRequest.Id.ToString(),
                new Dictionary<string, string>
                {
                    ["gameName"] = gameName,
                    ["tagLine"] = tagLine,
                    ["platformId"] = platform
                }),
            logger,
            ct);

        return CommandOutcome.Ok(new SeedRequestCreateResult
        {
            Id = seedRequest.Id,
            Status = seedRequest.Status,
            Created = true
        });
    }
}
