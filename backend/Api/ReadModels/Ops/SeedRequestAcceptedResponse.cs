using Observability.Ops;
namespace TrueMain.ReadModels.Ops;

/// <summary>
/// 202 body for an accepted seed request. <see cref="Created"/> is false when an existing
/// unprocessed request was returned instead (idempotency).
/// </summary>
public sealed record SeedRequestAcceptedResponse
{
    public Guid Id { get; init; }

    public SeedRequestStatus Status { get; init; }

    public bool Created { get; init; }
}
