using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Ops;

/// <summary>
/// Row counts of public tables as the planner estimates them, for the ops reads that must not
/// scan the tables they report on: <c>pg_class.reltuples</c> scaled to the table's current size.
/// <para>
/// Not <c>pg_stat_user_tables.n_live_tup</c>: the cumulative statistics are discarded on crash
/// recovery and only rebuilt by the next autovacuum, so after an unclean restart they undercount
/// badly. <c>reltuples</c> lives in the catalog and survives.
/// </para>
/// </summary>
internal static class PlannerRowEstimates
{
    /// <summary>
    /// One row per listed table that exists. The planner's own arithmetic
    /// (<c>table_block_relation_estimate_size</c>): the tuple density recorded by the last
    /// VACUUM or ANALYZE, times the pages the table holds now. An empty file holds no rows.
    /// A table with no density yet (<c>reltuples = -1</c> before its first VACUUM or ANALYZE,
    /// or analyzed while empty) falls back to <c>n_live_tup</c>: autovacuum analyzes such a
    /// table once <c>autovacuum_analyze_threshold</c> rows changed, so it is small or brand new,
    /// and the counter is the only per-table figure that costs no scan.
    /// </summary>
    public static async Task<IReadOnlyList<TableRowEstimate>> ReadAsync(
        TrueMainDbContext db,
        string[] tables,
        CancellationToken ct)
        => await db.Database
            .SqlQuery<TableRowEstimate>($"""
                SELECT c.relname AS "TableName",
                       (CASE
                            WHEN size.pages = 0 THEN 0
                            WHEN c.reltuples < 0 OR c.relpages = 0 THEN COALESCE(s.n_live_tup, 0)
                            ELSE c.reltuples / c.relpages * size.pages
                        END)::bigint AS "RowEstimate"
                FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                CROSS JOIN LATERAL (
                    SELECT pg_catalog.pg_relation_size(c.oid) / current_setting('block_size')::int AS pages
                ) size
                LEFT JOIN pg_catalog.pg_stat_user_tables s ON s.relid = c.oid
                WHERE n.nspname = 'public' AND c.relkind = 'r'
                  AND c.relname = ANY ({tables})
                """)
            .ToListAsync(ct);
}

internal sealed record TableRowEstimate(string TableName, long RowEstimate);
