using Microsoft.Extensions.Options;
using Npgsql;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>The read-only role's own small pool, apart from the one that serves the site.</summary>
public sealed class McpPostgres(IOptions<McpOptions> options) : IAsyncDisposable
{
    private readonly Lazy<NpgsqlDataSource> _dataSource = new(() => NpgsqlDataSource.Create(
        new NpgsqlConnectionStringBuilder(options.Value.PostgresConnectionString)
        {
            ApplicationName = "truemain-mcp",
            MaxPoolSize = McpCallRunner.MaxConcurrentCalls,
            CommandTimeout = options.Value.TimeoutSeconds
        }));

    public NpgsqlDataSource DataSource => _dataSource.Value;

    public ValueTask DisposeAsync() => _dataSource.IsValueCreated ? _dataSource.Value.DisposeAsync() : default;
}
