using System.Text.Json;
using AwesomeAssertions;
using Observability.Logging;
using Observability.Logging.Crash;
using TrueMain.UnitTests.Fixtures;

namespace TrueMain.UnitTests;

// Every failure path reports to the process-wide stderr, and terminal reports touch the static sentinel.
[Collection(ConsoleErrorCollection.Name)]
public sealed class CrashReporterTests : IDisposable
{
    private const string ProcessName = "CrashTestProcess";

    // Nothing listens on port 1: the driver fails server selection fast instead of hanging.
    private const string UnreachableMongo = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=200&connectTimeoutMS=200";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("truemain-crash-");

    private string CrashFile => Path.Combine(_directory.FullName, $"{ProcessName}.crash.jsonl");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void ReportUncleanShutdown_RecordsTheDeadRunsLifetimeAndMemory_NotTheLiveProcesses()
    {
        var started = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var previous = new CrashSentinelState
        {
            Status = CrashSentinel.StatusRunning,
            ProcessName = ProcessName,
            StartedAtUtc = started,
            LastSeenUtc = started.AddSeconds(90),
            WorkingSetBytes = 512L * 1024 * 1024,
            TotalManagedMemoryBytes = 256L * 1024 * 1024,
            Gen0Collections = 30,
            Gen1Collections = 20,
            Gen2Collections = 10
        };
        using var harness = new Harness(Options());

        harness.Reporter.ReportUncleanShutdown(previous);

        var report = SingleReport();
        report.GetProperty("Source").GetString().Should().Be(nameof(CrashSource.UncleanShutdown));
        report.GetProperty("UptimeSeconds").GetDouble().Should().Be(90);
        report.GetProperty("Gen2Collections").GetInt32().Should().Be(10);
        report.GetProperty("WorkingSetBytes").GetInt64().Should().Be(previous.WorkingSetBytes);
        report.GetProperty("Message").GetString().Should()
            .Contain("ran ~90s")
            .And.Contain("working set 512 MB")
            .And.Contain("GC gen0/1/2 30/20/10.");
    }

    [Fact]
    public void Report_WhenTheReportCannotBeBuilt_ReportsTheFailureAndWritesNothing()
    {
        using var harness = new Harness(Options());
        using var stderr = new StandardErrorCapture();

        var report = () => harness.Reporter.Report(CrashSource.TaskSchedulerUnobserved, new UnreadableException());

        report.Should().NotThrow();
        stderr.Text.Should().Contain("[CrashReporter] failed to build crash report");
        File.Exists(CrashFile).Should().BeFalse();
    }

    [Fact]
    public void Report_WhenTheCrashDirectoryCannotBeCreated_ReportsTheFileFailureInsteadOfThrowing()
    {
        var blocker = Path.Combine(_directory.FullName, "not-a-directory");
        File.WriteAllText(blocker, string.Empty);
        var options = Options();
        options.CrashFilePath = Path.Combine(blocker, "crashes");
        using var harness = new Harness(options);
        using var stderr = new StandardErrorCapture();

        var report = () => harness.Reporter.Report(CrashSource.TaskSchedulerUnobserved, new InvalidOperationException("boom"));

        report.Should().NotThrow();
        stderr.Text.Should().Contain("[CrashReporter] failed to write crash file");
    }

    [Fact]
    public void Report_WhenTheFullFileCannotBeRotated_StillAppendsTheReportToIt()
    {
        File.WriteAllText(CrashFile, "{\"earlier\":true}\n");
        // A directory squatting the rolled file's name makes the rotation's move fail.
        Directory.CreateDirectory(Path.Combine(_directory.FullName, $"{ProcessName}.crash.1.jsonl"));
        var options = Options();
        options.CrashFileMaxBytes = 1;
        using var harness = new Harness(options);
        using var stderr = new StandardErrorCapture();

        harness.Reporter.Report(CrashSource.TaskSchedulerUnobserved, new InvalidOperationException("boom"));

        stderr.Text.Should().Contain("[CrashReporter] failed to rotate crash file");
        var lines = File.ReadAllLines(CrashFile);
        lines.Should().HaveCount(2);
        lines[1].Should().Contain("boom");
    }

    [Fact]
    public void Report_WhenMongoIsUnreachable_KeepsTheFileCopyAndReportsTheMongoFailure()
    {
        var options = Options();
        options.ConnectionString = UnreachableMongo;
        options.CrashMongoWriteTimeout = TimeSpan.FromSeconds(5);
        using var harness = new Harness(options);
        using var stderr = new StandardErrorCapture();

        harness.Reporter.Report(CrashSource.TaskSchedulerUnobserved, new InvalidOperationException("boom"));

        harness.Context.IsActive.Should().BeTrue();
        stderr.Text.Should().Contain("[CrashReporter] failed to persist crash to Mongo");
        SingleReport().GetProperty("Message").GetString().Should().Be("boom");
    }

    private MongoLoggingOptions Options() => new()
    {
        ProcessName = ProcessName,
        CrashFilePath = _directory.FullName,
        // No connection string: the Mongo write is skipped unless a test opts in.
        ConnectionString = null
    };

    private sealed class Harness : IDisposable
    {
        private readonly RecentLogTailProvider _tail;

        public Harness(MongoLoggingOptions options)
        {
            var wrapped = Microsoft.Extensions.Options.Options.Create(options);
            Context = new MongoLogContext(wrapped);
            _tail = new RecentLogTailProvider(wrapped);
            Reporter = new CrashReporter(Context, wrapped, _tail);
        }

        public MongoLogContext Context { get; }

        public CrashReporter Reporter { get; }

        public void Dispose()
        {
            _tail.Dispose();
            Context.Dispose();
        }
    }

    private JsonElement SingleReport()
    {
        var lines = File.ReadAllLines(CrashFile);
        lines.Should().ContainSingle();
        return JsonDocument.Parse(lines[0]).RootElement.Clone();
    }

    /// <summary>An exception whose message cannot be read, the way a broken custom exception can fail mid-crash.</summary>
    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new InvalidOperationException("message unavailable");
    }
}
