using System.ComponentModel.DataAnnotations;

namespace TrueMain.Requests.Champions;

/// <summary>
/// Query parameters for <c>GET /champions/directory</c>. <see cref="Page"/>, <see cref="PageSize"/>
/// and <see cref="ChampionId"/> carry <see cref="RangeAttribute"/>s, so an out-of-range value is a
/// 400 at binding time. <see cref="Sort"/> and <see cref="Order"/> are presentation preferences: an
/// unknown value falls back to the default order.
/// </summary>
public sealed record ChampionDirectoryQuery
{
    public string? Patch { get; init; }

    public string? EloBracket { get; init; }

    /// <summary>Mains only (the default) or every tracked player with games on the champion.</summary>
    public bool? TruemainsOnly { get; init; }

    public string? Position { get; init; }

    [Range(1, int.MaxValue)]
    public int? ChampionId { get; init; }

    /// <summary><c>pickRate</c> (default), <c>winRate</c>, <c>banRate</c>, <c>games</c> or <c>tier</c>.</summary>
    public string? Sort { get; init; }

    /// <summary><c>desc</c> (default, strongest first) or <c>asc</c>.</summary>
    public string? Order { get; init; }

    [Range(1, int.MaxValue)]
    public int? Page { get; init; }

    [Range(1, 100)]
    public int? PageSize { get; init; }
}
