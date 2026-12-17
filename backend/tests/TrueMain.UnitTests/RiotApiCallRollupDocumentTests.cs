using AwesomeAssertions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using Observability.Metrics;

namespace TrueMain.UnitTests;

/// <summary>
/// A rollup is read back whole by the latest-rate-limit lookup, so an element the class does not map
/// must not fail the read while older rollups still carry it.
/// </summary>
public sealed class RiotApiCallRollupDocumentTests
{
    [Fact]
    public void Deserialize_UnmappedElement_IsIgnored()
    {
        var bucket = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var stored = new BsonDocument
        {
            { "_id", ObjectId.GenerateNewId() },
            { "bucketStartUtc", bucket },
            { "endpoint", "match-v5.match" },
            { "statusCode", 200 },
            { "count", 3L },
            { "route", "europe" },
            { "routeKeyed", true }
        };

        var document = BsonSerializer.Deserialize<RiotApiCallRollupDocument>(stored);

        document.BucketStartUtc.Should().Be(bucket);
        document.Route.Should().Be("europe");
        document.Count.Should().Be(3);
    }
}
