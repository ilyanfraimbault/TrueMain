using TrueMain.Services.Champions.Builds;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// Optional narrowing for <see cref="ChampionBuildsQueryService.GetAsync"/>: pins the
/// champion-build aggregate to one player's games. Every scope row is already keyed on the
/// account, so this is a pure filter and the read model has the global response's shape.
/// </summary>
/// <param name="RiotAccountId">Resolved account whose games to scope to.</param>
/// <param name="PlatformId">
/// Riot platform of the account, pinned with the account id so the filter hits the composite
/// scope index.
/// </param>
/// <param name="MinGames">
/// Preferred minimum games (one patch and position) when picking the patch to render: the newest
/// patch clearing it, so a thin newest patch does not shadow a meaningful earlier one. It does not
/// gate the response (<c>ChampionResponse.MinSampleMet</c> flags a thin build). <c>0</c> disables
/// the preference.
/// </param>
public sealed record ChampionBuildsScope(
    Guid RiotAccountId,
    string PlatformId,
    int MinGames)
{
    /// <summary>
    /// The scope's part of a champion-read cache key. Spelled out rather than left to
    /// <c>ToString()</c>, so a new field that widens the read must be added here too, or the key would
    /// serve the stale answer.
    /// </summary>
    public string CacheToken() => $"{RiotAccountId}|{PlatformId}|{MinGames}";
}
