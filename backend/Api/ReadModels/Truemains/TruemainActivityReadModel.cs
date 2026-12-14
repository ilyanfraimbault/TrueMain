using System.Text.Json.Serialization;

namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// Activity-grid payload.
/// </summary>
/// <remarks>
/// <para>
/// The grid's unit is the day: every series is a window over the same live
/// <c>match_participants</c> rows, drawing one cell per UTC day inside it, played or not. Only
/// <see cref="Day"/>, the narrowest window, draws one cell per game.
/// </para>
/// <para>
/// They ship in one response as foldings of one snapshot of the rows, so flipping the window
/// cannot show two answers for the same afternoon.
/// </para>
/// </remarks>
public sealed class TruemainActivityReadModel
{
    /// <summary>
    /// One cell per UTC day over the last thirty days, clamped to the oldest game retention holds.
    /// </summary>
    public required TruemainActivitySeriesReadModel Month { get; init; }

    /// <summary>
    /// One cell per UTC day of the current patch, from its first game through today. The default view.
    /// </summary>
    public required TruemainActivitySeriesReadModel Patch { get; init; }

    /// <summary>One cell per UTC day over the last seven days, today included.</summary>
    public required TruemainActivitySeriesReadModel Week { get; init; }

    /// <summary>One cell per game played on the current UTC day; empty on a rest day.</summary>
    public required TruemainActivitySeriesReadModel Day { get; init; }
}

/// <summary>
/// One window of the activity grid.
/// </summary>
public sealed class TruemainActivitySeriesReadModel
{
    public required ActivityMode Mode { get; init; }

    /// <summary>
    /// The <c>major.minor</c> patch the window covers, on the patch series only; also
    /// <see langword="null"/> there when no tracked match has a parseable patch yet.
    /// </summary>
    public string? Patch { get; init; }

    /// <summary>
    /// Start of the window the series speaks for, or <see langword="null"/> when it holds no cell.
    /// Read off the emitted cells, so the claim and the squares cannot drift.
    /// </summary>
    public DateTime? CoverageFromUtc { get; init; }

    /// <summary>End of the window the series speaks for; see <see cref="CoverageFromUtc"/>.</summary>
    public DateTime? CoverageToUtc { get; init; }

    /// <summary>
    /// The cells, oldest first. Calendar windows emit a cell for every day they span, idle days
    /// included.
    /// </summary>
    public required IReadOnlyList<TruemainActivityBucketReadModel> Buckets { get; init; }

    /// <summary>Games across the whole window.</summary>
    public required int Games { get; init; }

    /// <summary>Wins across the whole window.</summary>
    public required int Wins { get; init; }

    /// <summary>
    /// Win rate across the window, or <see langword="null"/> when <see cref="Games"/> is 0, never 0:
    /// "measured at 0%" and "nothing measured" differ.
    /// </summary>
    public double? WinRate { get; init; }
}

/// <summary>
/// One cell of the activity grid: a UTC day on a calendar window, a single game on the day window.
/// </summary>
public sealed class TruemainActivityBucketReadModel
{
    /// <summary>
    /// Stable cell identity, unique within the series: <c>yyyy-MM-dd</c> on a calendar window, the
    /// match id on the day window.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Start of what the cell covers: 00:00 UTC of its day, or the game's start instant.
    /// </summary>
    public required DateTime StartUtc { get; init; }

    /// <summary>Games in the cell. <c>0</c> is a real answer: an idle day.</summary>
    public required int Games { get; init; }

    /// <summary>Wins in the cell.</summary>
    public required int Wins { get; init; }

    /// <summary>
    /// Win rate in the cell, or <see langword="null"/> when <see cref="Games"/> is 0: "lost every game"
    /// (0) and "did not play" (null) must not render alike.
    /// </summary>
    public double? WinRate { get; init; }

    /// <summary>
    /// Champion played, on the day window only; <see langword="null"/> on a calendar cell, which can
    /// span several champions.
    /// </summary>
    public int? ChampionId { get; init; }
}

/// <summary>Which window an activity series covers.</summary>
public enum ActivityMode
{
    /// <summary>The last thirty UTC days.</summary>
    [JsonStringEnumMemberName("month")]
    Month,

    /// <summary>Every UTC day of the current patch.</summary>
    [JsonStringEnumMemberName("patch")]
    Patch,

    /// <summary>The last seven UTC days.</summary>
    [JsonStringEnumMemberName("week")]
    Week,

    /// <summary>Today's games, one cell each.</summary>
    [JsonStringEnumMemberName("day")]
    Day
}
