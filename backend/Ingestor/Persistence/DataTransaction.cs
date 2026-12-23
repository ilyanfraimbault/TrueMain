using Microsoft.EntityFrameworkCore.Storage;

namespace Ingestor.Persistence;

internal sealed class DataTransaction(IDbContextTransaction transaction) : IDataTransaction
{
    public Task CommitAsync(CancellationToken ct)
        => transaction.CommitAsync(ct);

    public ValueTask DisposeAsync()
        => transaction.DisposeAsync();
}
