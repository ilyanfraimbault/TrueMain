using Microsoft.Extensions.Options;
using MongoDB.Driver;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>The read-only user's own client, apart from the one that writes logs.</summary>
public sealed class McpMongo(IOptions<McpOptions> options) : IDisposable
{
    private readonly Lazy<MongoClient> _client = new(() =>
    {
        var settings = MongoClientSettings.FromConnectionString(options.Value.MongoConnectionString);
        settings.ApplicationName = "truemain-mcp";
        settings.MaxConnectionPoolSize = McpCallRunner.MaxConcurrentCalls;
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        return new MongoClient(settings);
    });

    public IMongoDatabase Database => _client.Value.GetDatabase(options.Value.MongoDatabase);

    public void Dispose()
    {
        if (_client.IsValueCreated)
        {
            _client.Value.Dispose();
        }
    }
}
