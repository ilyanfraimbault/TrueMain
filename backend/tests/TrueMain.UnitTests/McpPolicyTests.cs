using System.ComponentModel.DataAnnotations;
using AwesomeAssertions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using TrueMain.Mcp;
using TrueMain.Options;

namespace TrueMain.UnitTests;

public sealed class McpPolicyTests
{
    private static BsonArray Pipeline(string json) => BsonSerializer.Deserialize<BsonArray>(json);

    [Theory]
    [InlineData("""[{"$match":{"level":"Error"}},{"$group":{"_id":"$category","n":{"$sum":1}}},{"$sort":{"n":-1}}]""")]
    [InlineData("""[{"$facet":{"a":[{"$count":"n"}],"b":[{"$limit":1}]}}]""")]
    [InlineData("[]")]
    public void ReadPipeline_IsAccepted(string json)
        => FluentActions.Invoking(() => MongoPipelinePolicy.EnsureAllowed(Pipeline(json))).Should().NotThrow();

    [Theory]
    [InlineData("""[{"$out":"logs"}]""")]
    [InlineData("""[{"$merge":{"into":"logs"}}]""")]
    [InlineData("""[{"$lookup":{"from":"x","as":"y","pipeline":[]}}]""")]
    [InlineData("""[{"$currentOp":{}}]""")]
    [InlineData("""[{"$facet":{"a":[{"$out":"logs"}]}}]""")]
    [InlineData("""[{"$match":{"$where":"sleep(1)"}}]""")]
    [InlineData("""[{"$match":{"$or":[{"a":1},{"$where":"1"}]}}]""")]
    [InlineData("""[{"$project":{"a":{"$function":{"body":"x","args":[],"lang":"js"}}}}]""")]
    [InlineData("""[{"$group":{"_id":null,"a":{"$accumulator":{}}}}]""")]
    [InlineData("""[{"$match":{}, "$out":"logs"}]""")]
    [InlineData("""["$match"]""")]
    public void PipelineThatWritesOrRunsCode_IsRefused(string json)
        => FluentActions.Invoking(() => MongoPipelinePolicy.EnsureAllowed(Pipeline(json)))
            .Should().Throw<McpQueryException>();

    [Fact]
    public void OpsPath_KeepsItsQueryEncoded()
        => OpsReadPolicy.Resolve("logs", "level=Error&search=a b/../x")
            .Should().Be("/ops/logs?level=Error&search=a%20b%2F..%2Fx");

    [Theory]
    [InlineData("accounts/seed")]
    [InlineData("personas")]
    [InlineData("logs/../accounts/seed")]
    [InlineData("logs?x=1")]
    [InlineData("/logs")]
    [InlineData("LOGS")]
    [InlineData("")]
    public void OpsPathOutsideTheList_IsRefused(string path)
        => FluentActions.Invoking(() => OpsReadPolicy.Resolve(path, null)).Should().Throw<McpQueryException>();

    [Fact]
    public void Answer_SaysWhenItWasCut()
    {
        var text = new CappedText(maxRows: 2, maxCharacters: 100);

        text.TryAddRow("a").Should().BeTrue();
        text.TryAddRow("b").Should().BeTrue();
        text.ToString().Should().Be("a\nb\n(2 rows)");
        text.TryAddRow("c").Should().BeFalse();
        text.ToString().Should().StartWith("a\nb\n(2 rows, TRUNCATED");
    }

    [Fact]
    public void Answer_IsCutAtItsCharacterBudget()
        => new CappedText(maxRows: 10, maxCharacters: 5).TryAddRow("123456").Should().BeFalse();

    [Theory]
    [InlineData(null, null, null, 0)]
    [InlineData("short", "pg", "mongo", 1)]
    [InlineData("a-key-that-is-long-enough-0123456789", null, "mongo", 1)]
    [InlineData("a-key-that-is-long-enough-0123456789", "pg", "mongo", 0)]
    public void Options_RequireReadOnlyStoresOnceEnabled(string? key, string? postgres, string? mongo, int errors)
    {
        var options = new McpOptions { ApiKey = key, PostgresConnectionString = postgres, MongoConnectionString = mongo };

        ((IValidatableObject)options).Validate(new ValidationContext(options)).Should().HaveCount(errors);
    }
}
