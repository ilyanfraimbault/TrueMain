namespace Observability.Logging;

/// <summary>
/// A store's first-use index bootstrap. The flag is set only after a success, so a transient
/// Mongo failure retries on the next call instead of leaving the collection unindexed; two
/// first callers both running it is harmless, since every bootstrap is idempotent.
/// </summary>
internal sealed class EnsureOnce
{
    private int _done;

    public async Task RunAsync(Func<CancellationToken, Task> ensure, CancellationToken ct)
    {
        if (Volatile.Read(ref _done) != 0)
        {
            return;
        }

        await ensure(ct);
        Volatile.Write(ref _done, 1);
    }
}
