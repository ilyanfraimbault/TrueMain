using TrueMain.Options;
using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Composition;

/// <summary>
/// How loudly one selected game votes in the build aggregation.
/// <para>
/// Three factors, multiplied: how closely the game reproduces the requested draft, whether it was
/// played on the recommended patch, and whether a main piloted it. Multiplicative rather than
/// tiered, so no factor silences another: "the current patch counts more" must not become "nothing
/// else counts". The aggregator applies the win weight on top.
/// </para>
/// <para>Pure, so the weights can be tuned against a table of cases rather than a database.</para>
/// </summary>
public static class CompositionVoteWeight
{
    /// <summary>
    /// Vote weight of <paramref name="match"/> under <paramref name="options"/>.
    /// </summary>
    /// <param name="match">The selected game, carrying its similarity score, patch and pilot.</param>
    /// <param name="maxPossibleScore">
    /// Score a game reproducing every requested slot would reach. Zero when the request
    /// carried no slot at all, which leaves similarity out of the product entirely —
    /// every game then votes on patch and pilot alone.
    /// </param>
    /// <param name="options">Configured multipliers.</param>
    public static double For(
        CompositionMatchRef match,
        int maxPossibleScore,
        CompositionSearchOptions options)
    {
        var similarity = maxPossibleScore <= 0
            ? 1d
            : 1d + options.SimilarityWeightBoost * match.Score / maxPossibleScore;

        var patch = match.IsCurrentPatch
            ? options.CurrentPatchWeight
            : options.PreviousPatchWeight;

        var pilot = match.IsTruemain
            ? options.MainGameWeight
            : options.NonMainGameWeight;

        return similarity * patch * pilot;
    }
}
