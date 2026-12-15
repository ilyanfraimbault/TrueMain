using AwesomeAssertions;
using Observability.Logging;
using Observability.Logging.Crash;
using TrueMain.UnitTests.Fixtures;

namespace TrueMain.UnitTests;

// The sentinel keeps process-wide state and its failures go to the process-wide stderr.
[Collection(ConsoleErrorCollection.Name)]
public sealed class CrashSentinelTests : IDisposable
{
    private const string ProcessName = "SentinelTestProcess";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("truemain-sentinel-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void MarkRunning_LeavesARunningSentinelTheNextBootReadsBack()
    {
        var options = Options(_directory.FullName);

        CrashSentinel.MarkRunning(options, ProcessName);
        var previous = CrashSentinel.ReadPrevious(options, ProcessName);

        previous.Should().NotBeNull();
        previous!.Status.Should().Be(CrashSentinel.StatusRunning);
        previous.ProcessName.Should().Be(ProcessName);
        previous.LastSeenUtc.Should().BeOnOrAfter(previous.StartedAtUtc);
        previous.WorkingSetBytes.Should().BePositive();
    }

    [Fact]
    public void Refresh_AfterMarkStopped_DoesNotReviveTheRun()
    {
        var options = Options(_directory.FullName);

        CrashSentinel.MarkRunning(options, ProcessName);
        CrashSentinel.MarkStopped(options, ProcessName);
        CrashSentinel.Refresh(options, ProcessName);

        CrashSentinel.ReadPrevious(options, ProcessName)!.Status.Should().Be(CrashSentinel.StatusStopped);
    }

    [Fact]
    public void ReadPrevious_WithoutASentinel_ReportsNoPreviousRun()
        => CrashSentinel.ReadPrevious(Options(_directory.FullName), ProcessName).Should().BeNull();

    [Fact]
    public void ReadPrevious_OfACorruptSentinel_ReportsTheFailureAndTreatsItAsNoPreviousRun()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, $"{ProcessName}.sentinel.json"), "{ not json");
        using var stderr = new StandardErrorCapture();

        var previous = CrashSentinel.ReadPrevious(Options(_directory.FullName), ProcessName);

        previous.Should().BeNull();
        stderr.Text.Should().Contain("[CrashSentinel] failed to read previous sentinel");
    }

    [Fact]
    public void MarkRunning_WhenTheCrashDirectoryCannotBeCreated_ReportsInsteadOfThrowing()
    {
        // A regular file where the crash directory should be makes every write under it fail.
        var blocker = Path.Combine(_directory.FullName, "not-a-directory");
        File.WriteAllText(blocker, string.Empty);
        var options = Options(Path.Combine(blocker, "crashes"));
        using var stderr = new StandardErrorCapture();

        var markRunning = () => CrashSentinel.MarkRunning(options, ProcessName);

        markRunning.Should().NotThrow();
        stderr.Text.Should().Contain("[CrashSentinel] failed to write sentinel");
    }

    private static MongoLoggingOptions Options(string crashFilePath) => new() { CrashFilePath = crashFilePath };
}
