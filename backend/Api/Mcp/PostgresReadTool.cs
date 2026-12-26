using System.ComponentModel;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Npgsql;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>
/// Runs a caller-written query as the read-only role. What it may read is the role's business; this
/// class bounds what one query costs, in time, connections and answer size.
/// </summary>
[McpServerToolType]
public sealed class PostgresReadTool(McpPostgres postgres, McpCallRunner runner, IOptions<McpOptions> options)
{
    private const int MaxCellCharacters = 2_000;

    [McpServerTool(Name = "postgres_query", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Run one read-only SQL query on the TrueMain Postgres database. Tables are snake_case, columns are "
        + "quoted PascalCase: SELECT \"GameName\" FROM riot_accounts. Answers tab-separated text, capped in rows, "
        + "size and time: aggregate rather than list. The database is large, so filter on indexed columns.")]
    public Task<CallToolResult> QueryAsync(
        [Description("The SQL query.")] string sql,
        CancellationToken cancellationToken)
        => runner.RunAsync("postgres_query", token => ReadAsync(sql, token), cancellationToken);

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Running the caller's query is the purpose; the role it runs as can only read.")]
    private async Task<string> ReadAsync(string sql, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await postgres.DataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            {
                await readOnly.ExecuteNonQueryAsync(cancellationToken);
            }

            // Text for every type, so an answer never depends on the driver knowing a type.
            await using var command = new NpgsqlCommand(sql, connection, transaction) { AllResultTypesAreUnknown = true };

            // Sequential, so an oversized value is read up to the cap instead of being buffered whole.
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            var text = new CappedText(options.Value.MaxRows, options.Value.MaxCharacters);
            text.AddHeader(string.Join('\t', Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)));
            while (await reader.ReadAsync(cancellationToken))
            {
                if (!text.TryAddRow(await ReadRowAsync(reader, cancellationToken)))
                {
                    // Otherwise disposing the reader would drain every row left.
                    command.Cancel();
                    break;
                }
            }

            return text.ToString();
        }
        catch (PostgresException exception)
        {
            throw new McpQueryException($"Postgres {exception.SqlState}: {exception.MessageText}", exception);
        }
    }

    private static async Task<string> ReadRowAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
    {
        var cells = new string[reader.FieldCount];
        var buffer = new char[MaxCellCharacters + 1];
        for (var column = 0; column < cells.Length; column++)
        {
            if (await reader.IsDBNullAsync(column, cancellationToken))
            {
                cells[column] = "NULL";
                continue;
            }

            using var value = await reader.GetTextReaderAsync(column, cancellationToken);
            var length = await value.ReadBlockAsync(buffer.AsMemory(), cancellationToken);
            var cell = new string(buffer, 0, Math.Min(length, MaxCellCharacters))
                .Replace('\t', ' ')
                .ReplaceLineEndings(" ");
            cells[column] = length > MaxCellCharacters ? cell + "…" : cell;
        }

        return string.Join('\t', cells);
    }
}
