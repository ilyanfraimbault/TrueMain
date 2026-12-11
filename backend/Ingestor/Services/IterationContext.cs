using Data.Pipeline;

namespace Ingestor.Services;

/// <summary>
/// Carries the id of the pipeline iteration (one full <c>RunModeAsync</c> pass)
/// currently executing on the calling async flow. The Worker begins a fresh
/// iteration at the start of each pass; <see cref="ProcessRunRecorder"/> reads
/// <see cref="CurrentIterationId"/> when it writes a run so every run of the pass
/// is stamped with the same iteration. Backed by an <c>AsyncLocal</c>, so the id
/// flows down the await chain without being shared across concurrent passes — a
/// run recorded outside any pass simply reads <see langword="null"/>.
///
/// <para>
/// Registered as a singleton: the single Worker loop sets the iteration at the top of each
/// pass and the (also-singleton) recorder reads it. The AsyncLocal value flows into every
/// awaited process in that pass but is isolated from any other async flow, so the
/// processes stay concurrent-safe.
/// </para>
/// </summary>
public sealed class IterationContext
{
    private readonly AsyncLocal<Guid?> _current = new();
    private readonly AsyncLocal<JobMode?> _currentMode = new();

    /// <summary>The iteration the calling flow is in, or null when outside a pass.</summary>
    public Guid? CurrentIterationId => _current.Value;

    /// <summary>
    /// The <see cref="JobMode"/> the current pass is running, or null outside a pass.
    /// Recorded on every run so a reader can tell which half of the pipeline a pass
    /// covered: since #1362 the sequence is split into a fetch lane and an aggregate
    /// lane, and an iteration that ran one of them is complete, not half-finished.
    /// </summary>
    public JobMode? CurrentJobMode => _currentMode.Value;

    /// <summary>
    /// Opens a new iteration on the calling async flow and returns it. The id and the
    /// mode are in effect until the returned scope is disposed, which restores the
    /// prior values (so nested or sequential passes don't leak into one another).
    /// </summary>
    /// <param name="mode">The job mode this pass is running.</param>
    public IIterationScope BeginIteration(JobMode mode)
    {
        var previous = _current.Value;
        var previousMode = _currentMode.Value;
        var iterationId = Guid.NewGuid();
        _current.Value = iterationId;
        _currentMode.Value = mode;
        return new IterationScope(this, iterationId, previous, previousMode);
    }

    private sealed class IterationScope(
        IterationContext owner,
        Guid iterationId,
        Guid? previous,
        JobMode? previousMode)
        : IIterationScope
    {
        private bool _disposed;

        public Guid IterationId => iterationId;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner._current.Value = previous;
            owner._currentMode.Value = previousMode;
        }
    }
}

/// <summary>An active iteration; disposing it ends the iteration on the flow.</summary>
public interface IIterationScope : IDisposable
{
    Guid IterationId { get; }
}
