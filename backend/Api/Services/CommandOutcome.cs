namespace TrueMain.Services;

/// <summary>How an ops write ended; <c>ToActionResult</c> maps each one to its HTTP answer.</summary>
public enum CommandStatus
{
    Ok,

    /// <summary>The request breaks a rule the caller can fix: a 400.</summary>
    Invalid,

    /// <summary>What the request names does not exist: a 404.</summary>
    NotFound,

    /// <summary>The target exists but its state refuses the write (already done, changed meanwhile): a 409.</summary>
    Conflict,
}

/// <summary>
/// The result of an ops write: its <see cref="Value"/> when it succeeded, else why it did not.
/// A service returns <see cref="CommandOutcome.Ok{T}"/> or one of the failures
/// (<see cref="CommandOutcome.Invalid"/>, <see cref="CommandOutcome.NotFound"/>,
/// <see cref="CommandOutcome.Conflict"/>), which convert to any <c>CommandOutcome&lt;T&gt;</c>.
/// </summary>
public sealed record CommandOutcome<T>(CommandStatus Status, T? Value = default, string? Error = null)
{
    public bool IsOk => Status == CommandStatus.Ok;

    public static implicit operator CommandOutcome<T>(CommandFailure failure) => new(failure.Status, default, failure.Error);
}

/// <summary>A failed <see cref="CommandOutcome{T}"/> before it is given a value type.</summary>
public readonly record struct CommandFailure(CommandStatus Status, string? Error);

/// <summary>The factories of <see cref="CommandOutcome{T}"/>.</summary>
public static class CommandOutcome
{
    public static CommandOutcome<T> Ok<T>(T value) => new(CommandStatus.Ok, value);

    public static CommandFailure Invalid(string error) => new(CommandStatus.Invalid, error);

    /// <summary>A 404; with an <paramref name="error"/>, the problem body carries it as its detail.</summary>
    public static CommandFailure NotFound(string? error = null) => new(CommandStatus.NotFound, error);

    public static CommandFailure Conflict(string error) => new(CommandStatus.Conflict, error);
}
