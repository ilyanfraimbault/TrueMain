using System.Reflection;
using Data.Pipeline;
using Ingestor.Processes;
using Ingestor.Processes.Summaries;
using Ingestor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Observability.Ops;

namespace TrueMain.UnitTests.Fixtures;

internal static class IngestorProcessTestExtensions
{
    /// <summary>
    /// Wraps the process in <see cref="RecordedProcess{TInner}"/> so tests that
    /// assert on the recorder keep the same semantics they had before
    /// the recorder was lifted out of every *Process.
    /// </summary>
    public static Task<IProcessRunSummary?> RunRecordedAsync<T>(
        this T process,
        IProcessRunRecorder recorder,
        CancellationToken ct = default)
        where T : IIngestorProcess
        => new RecordedProcess<T>(
                process,
                PipelineCatalog.Get(typeof(T).GetCustomAttribute<PipelineStepAttribute>()!.Mode),
                recorder,
                Substitute.For<IProcessRunStore>(),
                TimeProvider.System,
                NullLogger<RecordedProcess<T>>.Instance)
            .RunCoreAsync(RunInput.Whole, ct);
}
