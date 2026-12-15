using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Observability.Logging;
using Observability.Metrics;
using TrueMain.UnitTests.Fixtures;

namespace TrueMain.UnitTests;

// The sinks report a Mongo outage on the process-wide stderr.
[Collection(ConsoleErrorCollection.Name)]
public sealed class ObservabilitySinkOutageTests
{
    // Nothing listens on port 1: the driver fails server selection fast instead of hanging.
    private const string UnreachableMongo = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=200&connectTimeoutMS=200";
    private static readonly TimeSpan ReportTimeout = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task MongoLogSink_WhenMongoIsDown_ReportsTheOutageAndDropsTheBatchInsteadOfStopping()
    {
        var options = Microsoft.Extensions.Options.Options.Create(OutageOptions());
        var channel = new MongoLogChannel(options);
        using var context = new MongoLogContext(options);
        using var sink = new MongoLogSink(channel, context, options);
        using var stderr = new StandardErrorCapture();
        channel.TryWrite(new MongoLogRecord(
            DateTime.UtcNow, LogLevel.Error, "Tests", 0, "lost while Mongo is down", null, "Tests", "host", null));

        await sink.StartAsync(TestContext.Current.CancellationToken);
        var persistReported = await stderr.WaitForAsync("[MongoLogSink] failed to persist 1 log record(s)", ReportTimeout);
        await sink.StopAsync(TestContext.Current.CancellationToken);

        stderr.Text.Should().Contain("[MongoLogSink] failed to ensure indexes");
        persistReported.Should().BeTrue();
    }

    [Fact]
    public async Task RiotApiMetricsSink_WhenMongoIsDown_ReportsTheOutageAndDropsTheRollupsInsteadOfStopping()
    {
        var options = Microsoft.Extensions.Options.Options.Create(OutageOptions());
        var channel = new RiotApiMetricsChannel(options);
        using var context = new MongoLogContext(options);
        using var sink = new RiotApiMetricsSink(channel, context, options);
        using var stderr = new StandardErrorCapture();
        channel.TryWrite(new RiotApiCallRecord(
            DateTime.UtcNow, "match-v5.getMatch", "GET", 200, 42, "europe",
            null, null, null, null, null, null, "Tests"));

        await sink.StartAsync(TestContext.Current.CancellationToken);
        var persistReported = await stderr.WaitForAsync("[RiotApiMetricsSink] failed to persist 1 rollup(s)", ReportTimeout);
        await sink.StopAsync(TestContext.Current.CancellationToken);

        stderr.Text.Should().Contain("[RiotApiMetricsSink] failed to ensure indexes");
        persistReported.Should().BeTrue();
    }

    private static MongoLoggingOptions OutageOptions() => new()
    {
        ConnectionString = UnreachableMongo,
        BatchSize = 10,
        FlushInterval = TimeSpan.FromMilliseconds(100)
    };
}
