using AwesomeAssertions;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Options;
using Ingestor.Services;
using MongoDB.Driver;
using Observability.Logging;
using Observability.Ops;

namespace TrueMain.IntegrationTests;

/// <summary>
/// The <c>process_iterations</c> headers: written next to every iteration-stamped run
/// the ingestor records, and paged by
/// <see cref="ProcessRunStore.QueryIterationsAsync"/> without grouping the runs.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class ProcessIterationHeadersIntegrationTests(MongoFixture mongo) : MongoIntegrationTest(mongo)
{
    [Fact]
    public async Task RecordingARun_UpsertsOneHeaderPerIteration_AtItsEarliestStart()
    {
        var iterationContext = new IterationContext();
        using var context = BuildContext();
        var recorder = new ProcessRunRecorder(new ProcessRunStore(context), iterationContext, TimeProvider.System);
        var start = DateTime.UtcNow.AddMinutes(-10);

        Guid iterationId;
        using (var iteration = iterationContext.BeginIteration(JobMode.FetchLane))
        {
            iterationId = iteration.IterationId;
            await recorder.RecordStartAsync("Harvest", start.AddMinutes(2), CancellationToken.None);
            // A run starting earlier than the first one recorded pulls the header back.
            await recorder.RecordStartAsync("Discovery", start, CancellationToken.None);
        }

        // Outside a pass: no iteration, so no header.
        await recorder.RecordStartAsync("Scoring", start, CancellationToken.None);

        var headers = await Headers().Find(FilterDefinition<ProcessIterationDocument>.Empty).ToListAsync();
        headers.Should().ContainSingle();
        headers[0].Id.Should().Be(iterationId);
        headers[0].JobMode.Should().Be("FetchLane");
        headers[0].StartedAtUtc.Should().BeCloseTo(start, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task QueryIterations_PagesTheHeadersNewestFirst_WithTheFilteredTotal()
    {
        var now = DateTime.UtcNow;
        using var context = BuildContext();
        var store = new ProcessRunStore(context);
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        await store.InsertAsync(BuildRun(older, "MainAnalysis", now.AddHours(-2), "AggregateLane"), CancellationToken.None);
        await store.InsertAsync(BuildRun(newer, "Harvest", now.AddMinutes(-1), "FetchLane"), CancellationToken.None);

        var first = await store.QueryIterationsAsync(1, 1, false, null, now.AddMinutes(-5), CancellationToken.None);
        var second = await store.QueryIterationsAsync(2, 1, false, null, now.AddMinutes(-5), CancellationToken.None);
        var aggregateOnly = await store.QueryIterationsAsync(1, 10, false, ["AggregateLane"], now.AddMinutes(-5), CancellationToken.None);

        first.Total.Should().Be(2);
        first.Headers.Select(header => header.IterationId).Should().Equal(newer);
        second.Headers.Select(header => header.IterationId).Should().Equal(older);
        aggregateOnly.Total.Should().Be(1);
        aggregateOnly.Headers.Select(header => header.IterationId).Should().Equal(older);
    }

    private IMongoCollection<ProcessIterationDocument> Headers()
        => Mongo.GetCollection<ProcessIterationDocument>(MongoFixture.ProcessIterationsCollection);

    private static ProcessRunDocument BuildRun(Guid iterationId, string processName, DateTime startedAtUtc, string jobMode)
        => new()
        {
            Id = Guid.NewGuid(),
            IterationId = iterationId,
            ProcessName = processName,
            JobMode = jobMode,
            StartedAtUtc = startedAtUtc,
            FinishedAtUtc = startedAtUtc.AddMinutes(1),
            DurationMs = 60_000,
            Status = ProcessRunStatus.Success,
            Host = "test-host"
        };

    private MongoLogContext BuildContext()
        => new(Microsoft.Extensions.Options.Options.Create(new MongoLoggingOptions
        {
            ConnectionString = Mongo.ConnectionString,
            Database = MongoFixture.DatabaseName,
            Enabled = true
        }));
}
