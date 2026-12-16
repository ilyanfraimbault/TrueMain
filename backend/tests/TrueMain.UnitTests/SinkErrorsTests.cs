using AwesomeAssertions;
using Observability.Logging;

namespace TrueMain.UnitTests;

// Swaps the process-wide stderr, so it runs alone rather than beside tests that may write to it.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleErrorCollection
{
    public const string Name = "Console.Error";
}

[Collection(ConsoleErrorCollection.Name)]
public sealed class SinkErrorsTests
{
    [Fact]
    public void Report_WritesTheMessageToStandardError()
    {
        var original = Console.Error;
        using var captured = new StringWriter();
        Console.SetError(captured);
        try
        {
            SinkErrors.Report("[Sink] failed to persist");
        }
        finally
        {
            Console.SetError(original);
        }

        captured.ToString().Should().Contain("[Sink] failed to persist");
    }

    [Fact]
    public void Report_SwallowsAFailingStandardError()
    {
        var original = Console.Error;
        using var failing = new ThrowingWriter();
        Console.SetError(failing);
        try
        {
            var report = () => SinkErrors.Report("unreachable");
            report.Should().NotThrow();
        }
        finally
        {
            Console.SetError(original);
        }
    }

    private sealed class ThrowingWriter : StringWriter
    {
        public override void WriteLine(string? value) => throw new IOException("stderr is gone");
    }
}
