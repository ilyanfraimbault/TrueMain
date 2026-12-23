using System.Text;
using Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Ingestor.Processes.Components.IncrementalFolds;

/// <summary>
/// One additive aggregate table, as the incremental folds write it: a batch of
/// accumulated rows goes in as one <c>INSERT … SELECT FROM unnest(…)</c>, and a row whose
/// key already exists has each counter <em>added</em> to the stored one
/// (<c>ON CONFLICT (keys) DO UPDATE SET x = table.x + EXCLUDED.x</c>) rather than replaced.
/// That is what lets a fold touch each match exactly once and still converge on the totals
/// a full recompute would give.
///
/// <para>
/// Every table it writes carries a generated <c>"Id"</c> (<c>gen_random_uuid()</c>) and an
/// <c>"AggregatedAtUtc"</c> stamp overwritten on conflict, and the key columns must be
/// exactly the columns of the table's unique index (the conflict target is matched as a
/// set, so their order does not matter). Column names are compile-time constants of the
/// declaring fold, never input, and every value goes through a typed array parameter.
/// </para>
///
/// <para>
/// A table several writers hit concurrently takes its rows in conflict-key order
/// (<see cref="OrderByKey"/>, so concurrent writers lock in the same order), in the order the keys are declared;
/// a static attribute that is not a counter is kept when a batch does not know it
/// (<see cref="Coalesce{TValue}"/>).
/// </para>
/// </summary>
internal sealed class AdditiveUpsert<TRow>(string table)
{
    private readonly List<Column> _columns = [];
    private bool _orderByKey;
    private string? _sql;

    /// <summary>A column of the conflict target, inserted as-is and never updated.</summary>
    public AdditiveUpsert<TRow> Key<TValue>(string column, string sqlType, Func<TRow, TValue> select)
        => Add(column, sqlType, ColumnKind.Key, rows => rows.Select(select).ToArray());

    /// <summary>A counter: inserted as-is, added to the stored value on conflict.</summary>
    public AdditiveUpsert<TRow> Sum<TValue>(string column, string sqlType, Func<TRow, TValue> select)
        => Add(column, sqlType, ColumnKind.Sum, rows => rows.Select(select).ToArray());

    /// <summary>
    /// A nullable attribute: inserted as-is; on conflict the batch's value wins when it has one,
    /// else the stored value is kept (<c>COALESCE(EXCLUDED.x, table.x)</c>).
    /// </summary>
    public AdditiveUpsert<TRow> Coalesce<TValue>(string column, string sqlType, Func<TRow, TValue> select)
        => Add(column, sqlType, ColumnKind.Coalesce, rows => rows.Select(select).ToArray());

    /// <summary>
    /// Inserts the rows ordered by the key columns, in their declaration order, so concurrent
    /// writers lock the rows they share in the same order instead of deadlocking.
    /// </summary>
    public AdditiveUpsert<TRow> OrderByKey()
    {
        EnsureOpen();
        _orderByKey = true;
        return this;
    }

    /// <summary>The statement this table runs, built once from the declared columns.</summary>
    public string Sql => _sql ??= BuildSql();

    /// <summary>The table it writes; <c>AdditiveUpsertModelTests</c> checks it against the EF model.</summary>
    internal string Table => table;

    /// <summary>Its columns as declared: name, SQL type and whether the column is part of the conflict key.</summary>
    internal IReadOnlyList<(string Name, string SqlType, bool IsKey)> Columns
        => _columns.Select(column => (column.Name, column.SqlType, column.Kind == ColumnKind.Key)).ToList();

    /// <summary>Upserts <paramref name="rows"/>; a no-op (no round trip) when there are none.</summary>
    public async Task ExecuteAsync(
        TrueMainDbContext db,
        IReadOnlyCollection<TRow> rows,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var materialized = rows.ToList();
        var parameters = new object[_columns.Count + 1];
        parameters[0] = new NpgsqlParameter("aggAt", aggregatedAtUtc);
        for (var i = 0; i < _columns.Count; i++)
        {
            parameters[i + 1] = new NpgsqlParameter(ParameterName(i), _columns[i].Values(materialized));
        }

        await db.Database.ExecuteSqlRawAsync(Sql, parameters, ct);
    }

    private AdditiveUpsert<TRow> Add(
        string column,
        string sqlType,
        ColumnKind kind,
        Func<IReadOnlyList<TRow>, Array> values)
    {
        EnsureOpen();
        _columns.Add(new Column(column, sqlType, kind, values));
        return this;
    }

    private void EnsureOpen()
    {
        if (_sql is not null)
        {
            throw new InvalidOperationException($"The {table} upsert is already built; declare every column first.");
        }
    }

    private string BuildSql()
    {
        if (!_columns.Exists(c => c.Kind == ColumnKind.Key) || !_columns.Exists(c => c.Kind == ColumnKind.Sum))
        {
            throw new InvalidOperationException(
                $"The {table} upsert needs at least one key column and one additive column.");
        }

        var aliases = Enumerable.Range(0, _columns.Count).Select(ParameterName).ToList();
        var keyAliases = aliases.Where((_, i) => _columns[i].Kind == ColumnKind.Key).ToList();

        var sql = new StringBuilder();
        sql.Append("INSERT INTO ").Append(table).AppendLine();
        sql.Append("    (\"Id\", ")
            .AppendJoin(", ", _columns.Select(c => Quote(c.Name)))
            .AppendLine(", \"AggregatedAtUtc\")");
        sql.Append("SELECT gen_random_uuid(), ")
            .AppendJoin(", ", aliases.Select(a => "t." + a))
            .AppendLine(", @aggAt");
        sql.Append("FROM unnest(")
            .AppendJoin(", ", _columns.Select((c, i) => $"@{aliases[i]}::{c.SqlType}[]"))
            .AppendLine(")");
        sql.Append("    AS t(").AppendJoin(", ", aliases).AppendLine(")");
        if (_orderByKey)
        {
            sql.Append("ORDER BY ").AppendJoin(", ", keyAliases.Select(a => "t." + a)).AppendLine();
        }

        sql.Append("ON CONFLICT (")
            .AppendJoin(", ", _columns.Where(c => c.Kind == ColumnKind.Key).Select(c => Quote(c.Name)))
            .AppendLine(") DO UPDATE SET");

        foreach (var column in _columns.Where(c => c.Kind != ColumnKind.Key))
        {
            var name = Quote(column.Name);
            var stored = table + "." + name;
            sql.Append("    ").Append(name).Append(" = ")
                .Append(column.Kind == ColumnKind.Sum
                    ? $"{stored} + EXCLUDED.{name}"
                    : $"COALESCE(EXCLUDED.{name}, {stored})")
                .AppendLine(",");
        }

        sql.Append("    \"AggregatedAtUtc\" = EXCLUDED.\"AggregatedAtUtc\"");
        return sql.ToString();
    }

    private static string ParameterName(int index) => $"c{index}";

    private static string Quote(string column) => $"\"{column}\"";

    private enum ColumnKind
    {
        Key,
        Sum,
        Coalesce
    }

    private sealed record Column(string Name, string SqlType, ColumnKind Kind, Func<IReadOnlyList<TRow>, Array> Values);
}
