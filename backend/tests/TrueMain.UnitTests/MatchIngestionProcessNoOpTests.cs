using Data.Entities;
using Ingestor.Options;
using Ingestor.Persistence;
using Ingestor.Processes;
using Ingestor.Processes.Components.MatchIngestion;
using Ingestor.Processes.Summaries;
using Ingestor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Observability.Ops;
using TrueMain.UnitTests.Fixtures;

namespace TrueMain.UnitTests;

public sealed class MatchIngestionProcessNoOpTests
{
    [Fact]
    public async Task RunAsync_WhenPlatformsNormalizeToEmpty_RecordsNoOp()
    {
        var sessionFactory = Substitute.For<IDataSessionFactory>();
        var runRecorder = Substitute.For<IProcessRunRecorder>();
        var matchClaimService = Substitute.For<IMatchClaimService>();
        var matchSnapshotWriter = Substitute.For<IMatchSnapshotWriter>();
        var timelineIngestionService = Substitute.For<ITimelineIngestionService>();
        var accountValidationService = Substitute.For<IAccountValidationService>();

        var process = new MatchIngestionProcess(
            NullLogger<MatchIngestionProcess>.Instance,
            sessionFactory,
            matchClaimService,
            matchSnapshotWriter,
            timelineIngestionService,
            accountValidationService,
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions
            {
                Platforms = [" ", "  "]
            }));

        await process.RunRecordedAsync(runRecorder);

        await runRecorder.Received(1).RecordStartAsync(
            "MatchIngestion",
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());

        await runRecorder.Received(1).RecordAsync(
            Arg.Any<Guid>(),
            "MatchIngestion",
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            ProcessRunStatus.Success,
            Arg.Any<IProcessRunSummary>(),
            null,
            Arg.Any<CancellationToken>());

        await matchClaimService.DidNotReceive()
            .ClaimAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<int>(), Arg.Any<double>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }
}
