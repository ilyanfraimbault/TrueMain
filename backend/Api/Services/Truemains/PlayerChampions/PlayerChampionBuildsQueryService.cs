using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Builds;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.PlayerChampions;

/// <summary>
/// Player-scoped variant of the champion builds query: resolves the <c>{gameName}-{tagLine}</c> name
/// tag, then asks the shared <see cref="Champions.Builds.ChampionBuildsQueryService"/> for the
/// global page's <see cref="ChampionResponse"/>, computed from that player's games on the champion.
/// </summary>
public sealed class PlayerChampionBuildsQueryService(
    TruemainAccountResolver resolver,
    ChampionBuildsQueryService buildsQueryService,
    IOptions<ChampionsListOptions> championsOptions)
{
    /// <summary>
    /// The player-scoped builds for the <paramref name="scope"/>'s champion. <see langword="null"/> when
    /// the name tag is malformed, no account matches, or the player has no aggregate scope for the
    /// champion; the controller maps it to 404. A thin sample still renders, flagged by
    /// <c>MinSampleMet</c>.
    /// </summary>
    public async Task<ChampionResponse?> GetAsync(
        string nameTag,
        ChampionScope scope,
        CancellationToken ct)
    {
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        return await buildsQueryService.GetAsync(
            scope,
            new ChampionBuildsScope(account.Id, account.PlatformId, championsOptions.Value.MinPlayerBuildGames),
            ct);
    }
}
