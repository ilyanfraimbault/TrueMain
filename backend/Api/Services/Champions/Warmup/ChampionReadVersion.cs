using Microsoft.Extensions.Options;
using TrueMain.Options;

namespace TrueMain.Services.Champions.Warmup;

/// <summary>
/// The version the champion read cache answers from once the warm-up runs.
/// </summary>
/// <remarks>
/// <para>
/// Readers stay on the published version: <see cref="ChampionCacheWarmer"/> fills the next version
/// first, on its own requests, and <see cref="Publish"/> moves every reader to it at once, so a
/// visitor never pays a cold read for a version change.
/// </para>
/// <para>
/// Until a first pass publishes, readers read the pass begun last (<see cref="BeginPass"/>), so a
/// visitor let in cold joins the pass's single flights and is served what it already computed,
/// rather than running the same reads beside it. <see cref="Current"/> is null before any pass, and
/// always with the warm-up off: <see cref="Scopes.ChampionReadCache"/> then follows the
/// aggregation stamp.
/// </para>
/// </remarks>
public sealed class ChampionReadVersion(TimeProvider clock, IOptions<ChampionWarmupOptions> options)
{
    // Ambient because a warm pass goes through the whole request pipeline and every read behind it
    // asks the same cache: threading a version through every query service would change all of them.
    private static readonly AsyncLocal<string?> Warming = new();

    private volatile string? _published;

    private volatile string? _begun;

    /// <summary>
    /// The secret a warm request carries in <see cref="HeaderName"/>, drawn per process: the
    /// header reaches the API through web's proxy like any other, and only the warmer knows this.
    /// </summary>
    public string RequestKey { get; } = Guid.NewGuid().ToString("N");

    /// <summary>The header marking a warm pass's own requests: the key, a colon, the version.</summary>
    public const string HeaderName = "X-Champion-Warm-Pass";

    /// <summary>
    /// The version this request reads: its warm pass's, else the published one, else the pass
    /// begun last.
    /// </summary>
    public string? Current => Warming.Value ?? _published ?? _begun;

    /// <summary>True on a warm pass's own requests.</summary>
    public bool IsWarming => Warming.Value is not null;

    /// <summary>True once a first pass has completed.</summary>
    public bool HasPublished => _published is not null;

    /// <summary>When this process started waiting for its first pass.</summary>
    public DateTimeOffset StartedAt { get; } = clock.GetUtcNow();

    /// <summary>
    /// How long this request's answer may be cached: a pass's entries must outlive the wait for the
    /// next pass, or they would go cold mid-version, and so must those a visitor fills for the
    /// first pass, which reuses them. Anything else keeps <paramref name="otherwise"/>.
    /// </summary>
    public TimeSpan EntryLifetime(TimeSpan otherwise)
        => IsWarming || (_published is null && _begun is not null) ? options.Value.WarmedEntryLifetime : otherwise;

    /// <summary>
    /// Starts the warmer's pass on <paramref name="version"/>: puts the current async flow on it,
    /// and readers too until a first pass publishes.
    /// </summary>
    public void BeginPass(string version)
    {
        _begun = version;
        EnterPass(version);
    }

    /// <summary>Puts the current async flow on <paramref name="version"/>, for its duration.</summary>
    public void EnterPass(string version) => Warming.Value = version;

    /// <summary>
    /// Takes the value of <see cref="HeaderName"/>: enters the pass it names if the key matches,
    /// and leaves the request an ordinary one otherwise.
    /// </summary>
    public bool TryEnterPass(string? headerValue)
    {
        if (headerValue is null || !headerValue.StartsWith(RequestKey + ":", StringComparison.Ordinal))
        {
            return false;
        }

        EnterPass(headerValue[(RequestKey.Length + 1)..]);
        return true;
    }

    /// <summary>Moves every reader to <paramref name="version"/>.</summary>
    public void Publish(string version) => _published = version;
}
