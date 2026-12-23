using Microsoft.AspNetCore.Mvc.Testing;

namespace TrueMain.TestKit;

/// <summary>
/// The API host an endpoint test boots when it needs no setting of its own: the baseline of
/// <see cref="TrueMainWebApplicationFactory{TEntryPoint}"/>, plus, when given a
/// <see cref="MongoFixture"/>, the Mongo stores pointed at that container with the log sink
/// muted, so the only documents a test reads are the ones it seeded or the host wrote for it.
/// </summary>
public sealed class ApiFactory : TrueMainWebApplicationFactory<Program>
{
    public ApiFactory(
        PostgresFixture postgres,
        IReadOnlyCollection<KeyValuePair<string, string?>>? extraConfiguration = null)
        : base(postgres, extraConfiguration)
    {
    }

    public ApiFactory(
        PostgresFixture postgres,
        MongoFixture mongo,
        IReadOnlyCollection<KeyValuePair<string, string?>>? extraConfiguration = null)
        : base(postgres, [.. MongoStores(mongo), .. extraConfiguration ?? []])
    {
    }

    private static KeyValuePair<string, string?>[] MongoStores(MongoFixture mongo) =>
    [
        new("MongoLogging:ConnectionString", mongo.ConnectionString),
        new("MongoLogging:Database", MongoFixture.DatabaseName),
        new("MongoLogging:MinimumLevel", "None")
    ];
}

/// <summary>
/// The two clients an endpoint test sends requests with, both on <c>https://localhost</c>. The
/// ops one carries <see cref="TrueMainWebApplicationFactory{TEntryPoint}.DefaultOpsApiKey"/>, the
/// key every test host boots with.
/// </summary>
public static class ApiClients
{
    public static HttpClient CreateHttpsClient<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory)
        where TEntryPoint : class
        => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public static HttpClient CreateOpsClient<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory)
        where TEntryPoint : class
    {
        var client = factory.CreateHttpsClient();
        client.DefaultRequestHeaders.Add("X-Ops-Key", TrueMainWebApplicationFactory<TEntryPoint>.DefaultOpsApiKey);
        return client;
    }
}
