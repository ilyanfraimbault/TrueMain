using Data.Entities;
using Ingestor.Processes.Summaries;
using Ingestor.Services;
using Observability.Ops;

namespace TrueMain.TestKit;

/// <summary>
/// No-op <see cref="IProcessRunRecorder"/> for tests that instantiate a
/// <see cref="Ingestor.Processes.RecordedProcess{TInner}"/> but don't care
/// about the persisted process run. Prefer a real <see cref="ProcessRunRecorder"/>
/// when the assertion checks the <c>ProcessRuns</c> table.
/// </summary>
public sealed class FakeProcessRunRecorder : IProcessRunRecorder
{
    public Task<Guid> RecordStartAsync(string processName, DateTime startedAtUtc, CancellationToken ct)
        => Task.FromResult(Guid.NewGuid());

    public Task RecordAsync(
        Guid runId,
        string processName,
        DateTime startedAtUtc,
        DateTime finishedAtUtc,
        ProcessRunStatus status,
        IProcessRunSummary? summary,
        string? error,
        CancellationToken ct)
        => Task.CompletedTask;

    public Task HeartbeatAsync(Guid runId, CancellationToken ct)
        => Task.CompletedTask;

    public Task<int> ReconcileOrphanedRunsAsync(IReadOnlyCollection<string> processNames, CancellationToken ct)
        => Task.FromResult(0);
}
