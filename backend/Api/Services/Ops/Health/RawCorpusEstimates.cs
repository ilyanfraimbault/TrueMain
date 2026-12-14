using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Ops.Health;

/// <summary>
/// The raw-corpus totals of <c>matches</c> and <c>match_participants</c> as the planner estimates
/// them: <c>pg_class.reltuples</c> scaled to the table's current size, the figure the Overview's
/// windows are estimated from too.
/// <para>
/// Not <c>pg_stat_user_tables.n_live_tup</c>: the cumulative statistics are discarded on crash
/// recovery and only rebuilt by the next autovacuum, so after an unclean restart they undercount
/// badly. <c>reltuples</c> lives in the catalog and survives.
/// </para>
/// <para>
/// An exact count is a full scan of the participant table, which can exceed the API's
/// <c>statement_timeout</c>. The estimate is table-wide rather than per queue, which costs nothing:
/// storage keeps the ranked queue only and retention drains anything else.
/// </para>
/// </summary>
internal sealed record RawCorpusEstimates(long? Matches, long? Participants, string? UnknownReason)
{
    public static async Task<RawCorpusEstimates> ReadAsync(TrueMainDbContext db, CancellationToken ct)
    {
        // The planner's own arithmetic (estimate_rel_size): the tuple density recorded by the
        // last VACUUM/ANALYZE, scaled to the table's current size. A table never vacuumed nor
        // analyzed has no density yet (reltuples = -1) and falls back to the live-tuple counter.
        var rows = await db.Database
            .SqlQuery<TableRowEstimate>($"""
                SELECT c.relname AS "TableName",
                       (CASE
                            WHEN c.reltuples < 0 OR c.relpages = 0 THEN COALESCE(s.n_live_tup, 0)
                            ELSE c.reltuples / c.relpages
                                 * (pg_catalog.pg_relation_size(c.oid) / current_setting('block_size')::int)
                        END)::bigint AS "RowEstimate"
                FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                LEFT JOIN pg_catalog.pg_stat_user_tables s ON s.relid = c.oid
                WHERE n.nspname = 'public' AND c.relkind = 'r'
                  AND c.relname IN ('matches', 'match_participants')
                """)
            .ToListAsync(ct);

        return From(rows);
    }

    /// <summary>
    /// Picks the two tables out of the catalog rows. A table the statistics view does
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

internal sealed record TableRowEstimate(string TableName, long RowEstimate);
