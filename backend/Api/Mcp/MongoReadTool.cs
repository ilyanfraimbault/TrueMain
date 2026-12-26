using System.ComponentModel;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>
/// Aggregations over the observability database. Structured JSON through the driver, never a shell:
/// evaluating caller-written JavaScript would be code execution on the server.
/// </summary>
[McpServerToolType]
public sealed class MongoReadTool(McpMongo mongo, McpCallRunner runner, IOptions<McpOptions> options)
{
    private static readonly JsonWriterSettings Json = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson };

    [McpServerTool(Name = "mongo_aggregate", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Run one aggregation pipeline on the TrueMain observability database (logs, crashes, process_runs, "
        + "riot_api_call_rollups, request_latency_rollups, db_table_size_snapshots…). A find is a pipeline with $match. "
        + "Fields are camelCase; dates are extended JSON: {\"$date\": \"2026-01-31T00:00:00Z\"}. Answers one JSON "
        + "document per line, capped in rows, size and time. An unknown collection answers the list.")]
    public Task<CallToolResult> AggregateAsync(
        [Description("The collection name.")] string collection,
        [Description("The pipeline, as a JSON array of stages.")] string pipeline,
        CancellationToken cancellationToken)
        => runner.RunAsync("mongo_aggregate", token => ReadAsync(collection, pipeline, token), cancellationToken);

    private async Task<string> ReadAsync(string collection, string pipeline, CancellationToken cancellationToken)
    {
        var stages = Parse(pipeline);
        MongoPipelinePolicy.EnsureAllowed(stages);
        try
        {
            var names = await (await mongo.Database.ListCollectionNamesAsync(cancellationToken: cancellationToken))
                .ToListAsync(cancellationToken);
            if (!names.Contains(collection) || collection.StartsWith("system.", StringComparison.Ordinal))
            {
                throw new McpQueryException(
                    $"Unknown collection. Known: {string.Join(", ", names.Order(StringComparer.Ordinal))}.");
            }

            // One more than the cap, so a cut answer is told from one that fits exactly.
            var bounded = stages.Cast<BsonDocument>().Append(new BsonDocument("$limit", options.Value.MaxRows + 1));
            using var cursor = await mongo.Database.GetCollection<BsonDocument>(collection).AggregateAsync<BsonDocument>(
                bounded.ToArray(),
                new AggregateOptions
                {
                    AllowDiskUse = false,
                    BatchSize = 100,
                    MaxTime = TimeSpan.FromSeconds(options.Value.TimeoutSeconds)
                },
                cancellationToken);
            var text = new CappedText(options.Value.MaxRows, options.Value.MaxCharacters);
            while (await cursor.MoveNextAsync(cancellationToken))
            {
                if (!cursor.Current.All(document => text.TryAddRow(document.ToJson(Json))))
                {
                    break;
                }
            }

            return text.ToString();
        }
        catch (MongoException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new McpQueryException($"Mongo: {exception.Message}", exception);
        }
    }

    private static BsonArray Parse(string pipeline)
    {
        try
        {
            return BsonSerializer.Deserialize<BsonArray>(pipeline);
        }
        catch (Exception exception) when (exception is FormatException or BsonException or InvalidOperationException)
        {
            throw new McpQueryException($"The pipeline is not a JSON array of stages: {exception.Message}", exception);
        }
    }
}
