using Data;

namespace TrueMain.Services.Ops.Health;

/// <summary>
/// The raw-corpus totals of <c>matches</c> and <c>match_participants</c> as the planner estimates
/// them (<see cref="PlannerRowEstimates"/>), the figure the Overview's windows are estimated from
/// too.
/// <para>
/// An exact count is a full scan of the participant table, which can exceed the API's
/// <c>statement_timeout</c>. The estimate is table-wide rather than per queue, which costs nothing:
/// storage keeps the ranked queue only and retention drains anything else.
/// </para>
/// </summary>
internal sealed record RawCorpusEstimates(long? Matches, long? Participants, string? UnknownReason)
{
    public static async Task<RawCorpusEstimates> ReadAsync(TrueMainDbContext db, CancellationToken ct)
        => From(await PlannerRowEstimates.ReadAsync(db, ["matches", "match_participants"], ct));

    /// <summary>
    /// Picks the two tables out of the catalog rows. A table the catalog does
    /// not list has no estimate to give, which is reported as such rather than as zero.
    /// </summary>
    public static RawCorpusEstimates From(IReadOnlyCollection<TableRowEstimate> rows)
    {
        long? Estimate(string table) => rows
            .Where(row => row.TableName == table)
            .Select(row => (long?)row.RowEstimate)
            .FirstOrDefault();

        var matches = Estimate("matches");
        var participants = Estimate("match_participants");

        return matches is null || participants is null
            ? new RawCorpusEstimates(matches, participants, "The table statistics do not list the raw match tables.")
            : new RawCorpusEstimates(matches, participants, null);
    }
}
