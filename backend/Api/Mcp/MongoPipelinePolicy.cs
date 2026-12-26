using System.Collections.Frozen;
using MongoDB.Bson;

namespace TrueMain.Mcp;

/// <summary>
/// Which aggregation pipelines the endpoint accepts. An allowlist of stages, so a stage that writes
/// (<c>$out</c>, <c>$merge</c>), reads another collection or is added by a later server is refused by
/// default; and no operator that runs JavaScript, at any depth.
/// </summary>
internal static class MongoPipelinePolicy
{
    private static readonly FrozenSet<string> Stages = new[]
    {
        "$addFields", "$bucket", "$bucketAuto", "$collStats", "$count", "$facet", "$group", "$indexStats", "$limit",
        "$match", "$project", "$replaceRoot", "$replaceWith", "$sample", "$set", "$skip", "$sort", "$sortByCount",
        "$unset", "$unwind"
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> JavaScriptOperators =
        new[] { "$accumulator", "$function", "$where" }.ToFrozenSet(StringComparer.Ordinal);

    public static void EnsureAllowed(IEnumerable<BsonValue> pipeline)
    {
        foreach (var value in pipeline)
        {
            if (value is not BsonDocument { ElementCount: 1 } stage)
            {
                throw new McpQueryException("Each pipeline stage must be an object with a single $stage key.");
            }

            var element = stage.GetElement(0);
            if (!Stages.Contains(element.Name))
            {
                throw new McpQueryException(
                    $"Stage {element.Name} is not allowed. Allowed: {string.Join(", ", Stages.Order(StringComparer.Ordinal))}.");
            }

            EnsureNoJavaScript(element.Value);
            if (element.Name == "$facet" && element.Value is BsonDocument facets)
            {
                foreach (var facet in facets)
                {
                    EnsureAllowed(facet.Value as BsonArray
                        ?? throw new McpQueryException("Each $facet entry must be a pipeline."));
                }
            }
        }
    }

    private static void EnsureNoJavaScript(BsonValue value)
    {
        switch (value)
        {
            case BsonJavaScript:
                throw new McpQueryException("JavaScript is not allowed.");
            case BsonDocument document:
                foreach (var element in document)
                {
                    if (JavaScriptOperators.Contains(element.Name))
                    {
                        throw new McpQueryException($"{element.Name} is not allowed.");
                    }

                    EnsureNoJavaScript(element.Value);
                }

                break;
            case BsonArray array:
                foreach (var item in array)
                {
                    EnsureNoJavaScript(item);
                }

                break;
        }
    }
}
