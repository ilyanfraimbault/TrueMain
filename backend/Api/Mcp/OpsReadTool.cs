using System.ComponentModel;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TrueMain.Authentication;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>Relays the admin's own reads, so a session sees the figures an operator sees.</summary>
[McpServerToolType]
public sealed class OpsReadTool(
    IHttpClientFactory httpClients,
    McpCallRunner runner,
    IOptions<McpOptions> options,
    IOptions<OpsOptions> opsOptions)
{
    public const string HttpClientName = "mcp-ops";

    [McpServerTool(Name = "ops_read", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Read one admin (/ops) view as JSON: pipeline-health, health-alerts, data-quality/detectors, riot-quota, "
        + "logs, crashes, db/tables, request-latency, process-runs and more. An unknown path answers the full list.")]
    public Task<CallToolResult> ReadAsync(
        [Description("The path under /ops, for example pipeline-health.")] string path,
        [Description("An optional query string, for example level=Error&pageSize=20.")] string? query = null,
        CancellationToken cancellationToken = default)
        => runner.RunAsync("ops_read", token => GetAsync(OpsReadPolicy.Resolve(path, query), token), cancellationToken);

    private async Task<string> GetAsync(string address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(options.Value.OpsBaseUrl, address));
        request.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, opsOptions.Value.ApiKey);
        using var httpClient = httpClients.CreateClient(HttpClientName);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var limit = options.Value.MaxCharacters;
        var text = body.Length > limit
            ? body[..limit] + "\n(TRUNCATED: narrow the query or ask for a smaller page.)"
            : body;
        return response.IsSuccessStatusCode
            ? text
            : throw new McpQueryException($"/ops answered {(int)response.StatusCode}: {text}");
    }
}
