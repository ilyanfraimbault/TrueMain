using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Data.Entities;
using Data.Pipeline;
using MongoDB.Driver;
using Observability.Ops;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class ProcessIterationsApiIntegrationTests(PostgresFixture fixture, MongoFixture mongo) : PostgresMongoIntegrationTest(fixture, mongo)
{
    [Fact]
    public async Task GetProcessIterationsAsync_GroupsRunsByIteration_NewestFirstWithOrderedChain()
    {
        var now = DateTime.UtcNow;
        var olderIteration = Guid.NewGuid();
        var newerIteration = Guid.NewGuid();

        await SeedAsync(
        [
            // Older iteration: a completed two-process chain.
            BuildRun(olderIteration, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-70)),
            BuildRun(olderIteration, "Scoring", ProcessRunStatus.Success, now.AddMinutes(-68)),

            // Newer iteration, still in flight: Discovery succeeded, Scoring failed,
            // MatchIngestion currently Running. Inserted out of order to prove the
            // endpoint orders the chain by StartedAtUtc, not insert order.
            BuildRunning(newerIteration, "MatchIngestion", now.AddMinutes(-1)),
            BuildRun(newerIteration, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-10)),
            BuildRun(newerIteration, "Scoring", ProcessRunStatus.Failed, now.AddMinutes(-6)),

            // An un-grouped historical run (no iteration) must NOT appear here.
            BuildRun(null, "LegacyJob", ProcessRunStatus.Success, now.AddMinutes(-200))
        ]);

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        var response = await client.GetAsync("/ops/process-iterations");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<IterationsContract>(ApiJson.Options);
        payload.Should().NotBeNull();

        // Only the two iteration-grouped passes — the legacy un-grouped run is excluded.
        payload!.Total.Should().Be(2);
        payload.Page.Should().Be(1);
        payload.Iterations.Should().HaveCount(2);

        // Newest iteration first.
        var newest = payload.Iterations[0];
        newest.IterationId.Should().Be(newerIteration);
        newest.IsRunning.Should().BeTrue();
        // Chain in pipeline (StartedAtUtc) order regardless of insert order.
        newest.Runs.Select(run => run.ProcessName)
            .Should().Equal("Discovery", "Scoring", "MatchIngestion");
        newest.Runs.Select(run => run.Status)
            .Should().Equal("Success", "Failed", "Running");

        var oldest = payload.Iterations[1];
        oldest.IterationId.Should().Be(olderIteration);
        oldest.IsRunning.Should().BeFalse();
        oldest.Runs.Select(run => run.ProcessName).Should().Equal("Discovery", "Scoring");
    }

    [Fact]
    public async Task GetProcessIterationsAsync_FinishedOnly_ExcludesTheInFlightIteration()
    {
        var now = DateTime.UtcNow;
        var finished = Guid.NewGuid();
        var running = Guid.NewGuid();

        // An older completed pass and a newer in-flight one (MatchIngestion is
        // Running with a fresh heartbeat, so it reads as genuinely running).
        await SeedAsync(
        [
            BuildRun(finished, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-30)),
            BuildRun(finished, "Scoring", ProcessRunStatus.Success, now.AddMinutes(-28)),
            BuildRun(running, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-2)),
            BuildRunning(running, "MatchIngestion", now.AddMinutes(-1))
        ]);

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        // Default: the in-flight pass is included and leads the list.
        var all = await GetPayloadAsync(client, "/ops/process-iterations");
        all.Total.Should().Be(2);
        all.Iterations.Should().HaveCount(2);
        all.Iterations[0].IterationId.Should().Be(running);
        all.Iterations[0].IsRunning.Should().BeTrue();

        // finishedOnly: the in-flight pass is dropped from BOTH the page and the
        // total, so a completed-history list paginates without an off-by-one.
        var finishedOnly = await GetPayloadAsync(client, "/ops/process-iterations?finishedOnly=true");
        finishedOnly.Total.Should().Be(1);
        finishedOnly.Iterations.Should().ContainSingle();
        finishedOnly.Iterations[0].IterationId.Should().Be(finished);
        finishedOnly.Iterations[0].IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task GetProcessIterationsAsync_PagesIterations()
    {
        var now = DateTime.UtcNow;
        // Three iterations, one minute apart.
        for (var i = 0; i < 3; i++)
        {
            await SeedAsync([BuildRun(Guid.NewGuid(), "Discovery", ProcessRunStatus.Success, now.AddMinutes(-i))]);
        }

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        var pageOne = await GetPayloadAsync(client, "/ops/process-iterations?page=1&pageSize=2");
        pageOne.Iterations.Should().HaveCount(2);
        pageOne.Total.Should().Be(3);
        pageOne.PageSize.Should().Be(2);

        var pageTwo = await GetPayloadAsync(client, "/ops/process-iterations?page=2&pageSize=2");
        pageTwo.Iterations.Should().HaveCount(1);
        pageTwo.Total.Should().Be(3);
        pageTwo.Page.Should().Be(2);
    }

    [Fact]
    public async Task GetProcessIterationsAsync_Lane_KeepsOnlyThePassesThatRanIt()
    {
        var now = DateTime.UtcNow;
        var fetch = Guid.NewGuid();
        var aggregate = Guid.NewGuid();
        var full = Guid.NewGuid();
        var single = Guid.NewGuid();

        await SeedAsync(
        [
            BuildRun(fetch, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-40), "FetchLane"),
            BuildRun(fetch, "MatchIngestion", ProcessRunStatus.Success, now.AddMinutes(-38), "FetchLane"),
            BuildRun(aggregate, "MainAnalysis", ProcessRunStatus.Success, now.AddMinutes(-30), "AggregateLane"),
            BuildRun(full, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-20), "Full"),
            BuildRun(full, "MainAnalysis", ProcessRunStatus.Success, now.AddMinutes(-18), "Full"),
            BuildRun(single, "Harvest", ProcessRunStatus.Success, now.AddMinutes(-10), "HarvestOnly")
        ]);

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        // Whole iterations come back, every run included, and the total counts the lane only.
        var fetchPage = await GetPayloadAsync(client, "/ops/process-iterations?lane=fetch");
        fetchPage.Total.Should().Be(2);
        fetchPage.Iterations.Select(iteration => iteration.IterationId).Should().Equal(full, fetch);
        fetchPage.Iterations[1].Runs.Should().HaveCount(2);

        var aggregatePage = await GetPayloadAsync(client, "/ops/process-iterations?lane=Aggregate");
        aggregatePage.Iterations.Select(iteration => iteration.IterationId).Should().Equal(full, aggregate);

        // An unknown lane filters nothing, the way an unknown status does on /process-runs.
        var unknown = await GetPayloadAsync(client, "/ops/process-iterations?lane=nope");
        unknown.Total.Should().Be(4);
    }

    [Fact]
    public async Task GetLatestProcessIterationsAsync_ListsEachLanesNewestPassOnce()
    {
        var now = DateTime.UtcNow;
        var olderFetch = Guid.NewGuid();
        var newerFetch = Guid.NewGuid();
        var aggregate = Guid.NewGuid();
        var single = Guid.NewGuid();

        await SeedAsync(
        [
            BuildRun(olderFetch, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-50), "FetchLane"),
            BuildRun(aggregate, "MainAnalysis", ProcessRunStatus.Success, now.AddMinutes(-40), "AggregateLane"),
            BuildRun(newerFetch, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-20), "FetchLane"),
            BuildRun(single, "Harvest", ProcessRunStatus.Success, now.AddMinutes(-10), "HarvestOnly")
        ]);

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        // The fetch lane's newest pass and the aggregate lane's, newest first; the older fetch
        // pass and the single-process one belong to no lane's latest.
        var latest = await client.GetFromJsonAsync<List<IterationContract>>("/ops/process-iterations/latest", ApiJson.Options);
        latest!.Select(iteration => iteration.IterationId).Should().Equal(newerFetch, aggregate);
    }

    [Fact]
    public async Task GetLatestProcessIterationsAsync_ListsAFullPassNewestOnBothLanesOnce()
    {
        var now = DateTime.UtcNow;
        var full = Guid.NewGuid();

        await SeedAsync(
        [
            BuildRun(Guid.NewGuid(), "Discovery", ProcessRunStatus.Success, now.AddMinutes(-40), "FetchLane"),
            BuildRun(full, "Discovery", ProcessRunStatus.Success, now.AddMinutes(-20), "Full"),
            BuildRun(full, "MainAnalysis", ProcessRunStatus.Success, now.AddMinutes(-18), "Full")
        ]);

        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateOpsClient();

        var latest = await client.GetFromJsonAsync<List<IterationContract>>("/ops/process-iterations/latest", ApiJson.Options);
        latest!.Should().ContainSingle().Which.IterationId.Should().Be(full);
    }

    [Fact]
    public async Task GetProcessIterationsAsync_ShouldRequireOpsApiKey()
    {
        await using var factory = new ApiFactory(Postgres, Mongo);
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/ops/process-iterations");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<IterationsContract> GetPayloadAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await response.Content.ReadFromJsonAsync<IterationsContract>(ApiJson.Options);
        payload.Should().NotBeNull();
        return payload!;
    }

    // The endpoint pages the iteration headers the store writes next to each run, so runs
    // seeded straight into the collection need their headers written the same way.
    private async Task SeedAsync(IReadOnlyList<ProcessRunDocument> runs)
    {
        await Mongo.GetCollection<ProcessRunDocument>(MongoFixture.ProcessRunsCollection).InsertManyAsync(runs);

        var headers = Mongo.GetCollection<ProcessIterationDocument>(MongoFixture.ProcessIterationsCollection);
        foreach (var run in runs)
        {
            if (run.IterationId is not { } iterationId)
            {
                continue;
            }

            await headers.UpdateOneAsync(
                Builders<ProcessIterationDocument>.Filter.Eq(doc => doc.Id, iterationId),
                Builders<ProcessIterationDocument>.Update
                    .Min(doc => doc.StartedAtUtc, run.StartedAtUtc)
                    .SetOnInsert(doc => doc.JobMode, run.JobMode),
                new UpdateOptions { IsUpsert = true });
        }
    }

    private static ProcessRunDocument BuildRun(
        Guid? iterationId,
        string processName,
        ProcessRunStatus status,
        DateTime startedAtUtc,
        string? jobMode = null)
        => new()
        {
            Id = Guid.NewGuid(),
            IterationId = iterationId,
            ProcessName = processName,
            StartedAtUtc = startedAtUtc,
            FinishedAtUtc = startedAtUtc.AddMinutes(1),
            DurationMs = (int)TimeSpan.FromMinutes(1).TotalMilliseconds,
            Status = status,
            Host = "test-host",
            JobMode = jobMode
        };

    // Fresh heartbeat (mirrors the start, as RecordStartAsync does in production)
    // so the read query reports this as Running rather than mapping a stale beat
    // to Abandoned.
    private static ProcessRunDocument BuildRunning(Guid? iterationId, string processName, DateTime startedAtUtc)
        => new()
        {
            Id = Guid.NewGuid(),
            IterationId = iterationId,
            ProcessName = processName,
            StartedAtUtc = startedAtUtc,
            FinishedAtUtc = startedAtUtc,
            DurationMs = 0,
            Status = ProcessRunStatus.Running,
            Host = "test-host",
            LastHeartbeatAtUtc = startedAtUtc
        };

    private sealed class IterationsContract
    {
        public IReadOnlyList<IterationContract> Iterations { get; init; } = [];

        public long Total { get; init; }

        public int Page { get; init; }

        public int PageSize { get; init; }
    }

    private sealed class IterationContract
    {
        public Guid IterationId { get; init; }

        public DateTime StartedAtUtc { get; init; }

        public DateTime LastActivityAtUtc { get; init; }

        public bool IsRunning { get; init; }

        public IReadOnlyList<IterationRunContract> Runs { get; init; } = [];
    }

    private sealed class IterationRunContract
    {
        public string ProcessName { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;
    }
}
