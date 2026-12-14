namespace TrueMain.Services.Champions.Composition;

/// <summary>
/// Input of the composition match search: the player's champion, position and the (possibly
/// partial) draft around them. Slots are keyed by normalised Riot team position. The composition is
/// a ranking signal, never a hard filter: any subset of slots, including none, is valid.
/// </summary>
public sealed record CompositionSearchCriteria
{
    public required int ChampionId { get; init; }

    /// <summary>Normalised Riot team position of the player.</summary>
    public required string Position { get; init; }

    /// <summary>
    /// Ally champions by position. An entry at the player's own position is ignored: that slot is the
    /// hard-filtered champion itself.
    /// </summary>
    public IReadOnlyDictionary<string, int> Allies { get; init; } =
        new Dictionary<string, int>();

    /// <summary>Enemy champions by position.</summary>
    public IReadOnlyDictionary<string, int> Enemies { get; init; } =
        new Dictionary<string, int>();

    /// <summary>
    /// Optional patch narrowing; accepts either <c>major.minor</c> or a full
    /// Riot game version (normalised by the service).
    /// </summary>
    public string? Patch { get; init; }

    /// <summary>
    /// Optional elo filter (band or <c>_PLUS</c> cumulative form), resolved to
    /// its bands by the service; null means every bracket.
    /// </summary>
    public string? EloBracket { get; init; }

    /// <summary>
    /// Optional player the games are restricted to, by PUUID; null means every player. A hard filter
    /// like the champion and position, not a ranking signal.
    /// </summary>
    public string? Puuid { get; init; }
}
