using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using TrueMain.Options;

namespace TrueMain.Authentication;

/// <summary>
/// Authenticates <c>/internal/mcp</c> with <c>Authorization: Bearer</c>, the header MCP clients send.
/// A key of its own rather than the ops key, which can also write.
/// </summary>
public sealed class McpAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptionsMonitor<McpOptions> mcpOptions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "McpKey";

    private const string Prefix = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers[HeaderNames.Authorization];
        if (header.Count != 1 || !header[0]!.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var configured = mcpOptions.CurrentValue.ApiKey;
        if (string.IsNullOrWhiteSpace(configured))
        {
            return Task.FromResult(AuthenticateResult.Fail("The MCP endpoint is disabled."));
        }

        if (!ApiKeyComparison.Matches(header[0]![Prefix.Length..].Trim(), configured))
        {
            Logger.LogWarning("MCP key rejected for {RemoteIp}.", Context.Connection.RemoteIpAddress);
            return Task.FromResult(AuthenticateResult.Fail("Invalid MCP key."));
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "mcp")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
