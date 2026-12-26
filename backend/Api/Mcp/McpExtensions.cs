using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using TrueMain.Authentication;
using TrueMain.Configuration;
using TrueMain.Options;

namespace TrueMain.Mcp;

public static class McpExtensions
{
    /// <summary>Under <c>/internal</c> because the public site's proxy refuses that prefix.</summary>
    public const string Route = "/internal/mcp";

    /// <summary>Registers the read-only MCP endpoint's key, stores and tools. See <see cref="McpOptions"/>.</summary>
    public static IServiceCollection AddTrueMainMcp(this IServiceCollection services)
    {
        services.AddApiOptions<McpOptions>();
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, McpAuthenticationHandler>(McpAuthenticationHandler.SchemeName, _ => { });
        services.AddSingleton<McpCallRunner>();
        services.AddSingleton<McpPostgres>();
        services.AddSingleton<McpMongo>();
        services.AddHttpClient(OpsReadTool.HttpClientName);
        services.AddMcpServer()
            .WithHttpTransport(transport => transport.Stateless = true)
            .WithTools<PostgresReadTool>()
            .WithTools<MongoReadTool>()
            .WithTools<OpsReadTool>();
        return services;
    }

    /// <summary>Maps the endpoint only when a key is configured, so an environment without one answers 404.</summary>
    public static void MapTrueMainMcp(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<McpOptions>>().Value.IsEnabled)
        {
            app.MapMcp(Route).RequireAuthorization(
                new AuthorizeAttribute { AuthenticationSchemes = McpAuthenticationHandler.SchemeName });
        }
    }
}
