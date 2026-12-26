using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using Npgsql;
using TrueMain.Mcp;

namespace TrueMain.IntegrationTests;

/// <summary><c>/internal/mcp</c> end to end: who may call it, what each tool reads, and what is refused.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class McpApiIntegrationTests(PostgresFixture postgres, MongoFixture mongo) : MongoIntegrationTest(mongo)
{
    private const string Key = "test-mcp-key-0123456789-abcdefghijklmnop";
    private const string Role = "mcp_test_reader";

    private McpFactory CreateFactory(string? key = Key)
    {
        using var connection = new NpgsqlConnection(postgres.ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(
            $"""
             DO $$ BEGIN
               IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{Role}') THEN
                 CREATE ROLE {Role} LOGIN PASSWORD '{Role}' IN ROLE pg_read_all_data;
               END IF;
             END $$
             """,
            connection);
        command.ExecuteNonQuery();
        var readOnly = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Username = Role, Password = Role };
        return new McpFactory(
            postgres,
            [
                new("Mcp:ApiKey", key),
                new("Mcp:PostgresConnectionString", readOnly.ConnectionString),
                new("Mcp:MongoConnectionString", Mongo.ConnectionString),
                new("Mcp:MongoDatabase", MongoFixture.DatabaseName),
                new("Mcp:MaxRows", "3"),
                new("Mcp:TimeoutSeconds", "3")
            ]);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? key, string method, object parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpExtensions.Route)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters })
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (key is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        return await client.SendAsync(request);
    }

    private static async Task<(bool IsError, string Text)> CallAsync(HttpClient client, string tool, object arguments)
    {
        using var response = await PostAsync(client, Key, "tools/call", new { name = tool, arguments });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        var json = body.Split('\n').FirstOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal))?[5..] ?? body;
        using var document = JsonDocument.Parse(json);
        var result = document.RootElement.GetProperty("result");
        return (
            result.TryGetProperty("isError", out var isError) && isError.GetBoolean(),
            result.GetProperty("content")[0].GetProperty("text").GetString()!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key-0123456789-abcdefghijklmnop")]
    public async Task Call_IsRefusedWithoutTheKey(string? key)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await PostAsync(client, key, "tools/list", new { });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Endpoint_DoesNotExistWithoutAConfiguredKey()
    {
        await using var factory = CreateFactory(key: null);
        using var client = factory.CreateClient();

        using var response = await PostAsync(client, Key, "tools/list", new { });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Postgres_AnswersRowsAsText()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (isError, text) = await CallAsync(client, "postgres_query",
            new { sql = "SELECT 1 AS a, NULL AS b, ARRAY[1,2] AS c, E'x\\ty' AS d" });

        isError.Should().BeFalse(text);
        text.Should().Be("a\tb\tc\td\n1\tNULL\t{1,2}\tx y\n(1 rows)");
    }

    [Fact]
    public async Task Postgres_CutsALongAnswerAndStaysUsable()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        for (var call = 0; call < 3; call++)
        {
            var (isError, text) = await CallAsync(client, "postgres_query",
                new { sql = "SELECT n, repeat('x', 5000) AS filler FROM generate_series(1, 5000000) n" });

            isError.Should().BeFalse(text);
            text.Should().Contain("(3 rows, TRUNCATED").And.NotContain(new string('x', 2001));
        }
    }

    [Theory]
    [InlineData("DELETE FROM riot_accounts")]
    [InlineData("COMMIT; DELETE FROM riot_accounts")]
    [InlineData("COMMIT; SET SESSION CHARACTERISTICS AS TRANSACTION READ WRITE; CREATE TABLE mcp_leak (a int)")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    public async Task Postgres_RefusesAnythingButReads(string sql)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (isError, text) = await CallAsync(client, "postgres_query", new { sql });

        isError.Should().BeTrue();
        text.Should().MatchRegex("Postgres (25006|42501)");
    }

    [Fact]
    public async Task Postgres_StopsAtTheDeadline()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (isError, text) = await CallAsync(client, "postgres_query", new { sql = "SELECT pg_sleep(20)" });

        isError.Should().BeTrue();
        text.Should().Contain("Stopped after 3 s.");
    }

    [Fact]
    public async Task Mongo_AnswersDocumentsAndSaysWhenItCuts()
    {
        var logs = Mongo.GetCollection<BsonDocument>(MongoFixture.LogsCollection);
        await logs.InsertManyAsync(Enumerable.Range(1, 5).Select(n => new BsonDocument { { "_id", n }, { "seed", "mcp" } }));
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (_, whole) = await CallAsync(client, "mongo_aggregate",
            new { collection = "logs", pipeline = """[{"$match":{"seed":"mcp","_id":{"$lte":3}}},{"$sort":{"_id":1}},{"$project":{"_id":1}}]""" });
        var (_, cut) = await CallAsync(client, "mongo_aggregate",
            new { collection = "logs", pipeline = """[{"$match":{"seed":"mcp"}}]""" });

        whole.Should().EndWith("(3 rows)").And.Contain("\"_id\" : 1");
        cut.Should().Contain("(3 rows, TRUNCATED");
    }

    [Theory]
    [InlineData("logs", """[{"$out":"logs"}]""", "$out is not allowed")]
    [InlineData("nope", "[]", "Unknown collection")]
    [InlineData("logs", "{not json", "not a JSON array")]
    public async Task Mongo_RefusesAndExplains(string collection, string pipeline, string reason)
    {
        await Mongo.GetCollection<BsonDocument>(MongoFixture.LogsCollection).InsertOneAsync([]);
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (isError, text) = await CallAsync(client, "mongo_aggregate", new { collection, pipeline });

        isError.Should().BeTrue();
        text.Should().Contain(reason);
    }

    [Fact]
    public async Task Ops_RelaysAnAllowedReadOnly()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var (readFailed, read) = await CallAsync(client, "ops_read", new { path = "health-alerts" });
        var (seedFailed, seed) = await CallAsync(client, "ops_read", new { path = "accounts/seed" });

        readFailed.Should().BeFalse(read);
        read.Should().StartWith("{");
        seedFailed.Should().BeTrue();
        seed.Should().Contain("Path not allowed");
    }

    /// <summary>Sends the API's calls to itself through the in-memory server, which has no port.</summary>
    private sealed class McpFactory(PostgresFixture postgres, IReadOnlyCollection<KeyValuePair<string, string?>> configuration)
        : TrueMainWebApplicationFactory<Program>(postgres, configuration)
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services
                .AddHttpClient(OpsReadTool.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => Server.CreateHandler()));
        }
    }
}
