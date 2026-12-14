using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Cross-origin policy for the public API, bound from <c>Cors:*</c>: the browser receives
/// <c>Access-Control-Allow-Origin</c> only for the hosts in <see cref="Origins"/>. Not named
/// <c>CorsOptions</c>, which would collide with ASP.NET Core's own.
/// </summary>
/// <remarks>
/// An empty list is a silent-failure trap: the policy still builds, but the browser rejects every
/// cross-origin request although the API answers. <c>appsettings.json</c> ships an empty array, so
/// an empty list fails the boot outside Development (<c>AddTrueMainCors</c>) and only warns under it.
/// </remarks>
public sealed class FrontendCorsOptions : IApiOptions
{
    public const string SectionName = "Cors";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Exact origins (scheme + host + port) allowed to make cross-origin browser
    /// requests, e.g. <c>https://truemain.app</c>. Must be non-empty outside
    /// Development.
    /// </summary>
    public string[] Origins { get; set; } = [];
}
