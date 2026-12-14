namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Storage footprint of a single table in the <c>public</c> schema, from <c>pg_catalog</c>. Byte
/// figures are <c>pg_total_relation_size</c> (total) = <c>pg_relation_size</c> (heap) +
/// <c>pg_indexes_size</c> (indexes) + TOAST.
/// </summary>
public sealed record TableStatRow
{
    /// <summary>
    /// <c>postgres</c> or <c>mongo</c>. Some tables and collections share a name, so the list says
    /// which is which.
    /// </summary>
    public string Engine { get; init; } = string.Empty;

    /// <summary>The Postgres table name, or the Mongo collection name.</summary>
    public string TableName { get; init; } = string.Empty;

    /// <summary>
    /// Planner live-tuple estimate for Postgres (0 before the first ANALYZE); an exact
    /// document count for Mongo, which reports one cheaply.
    /// </summary>
    public long RowEstimate { get; init; }

    public long TotalBytes { get; init; }

    public long TableBytes { get; init; }

    public long IndexBytes { get; init; }
}
