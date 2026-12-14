namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The most-played build for a <c>(champion, position)</c> on the active patch, just enough
/// for the directory to render inline; the full build stays on <c>GET /champions/{id}</c>.
/// </summary>
public sealed record TopBuildReadModel
{
    /// <summary>First completed item (<c>BuildItem0</c>) of the dominant
    /// <see cref="Data.Entities.ChampionDimBuild"/> for this slice.</summary>
    public int FirstItemId { get; init; }

    /// <summary>Primary keystone of the rune page tied to the dominant build.</summary>
    public int PrimaryKeystoneId { get; init; }

    /// <summary>Secondary tree (style) ID.</summary>
    public int SecondaryStyleId { get; init; }

    /// <summary>Item progression of the top <c>ChampionDimBuild</c>,
    /// <c>BuildItem0</c>..<c>BuildItem6</c> stripped of zero slots: the most common exact
    /// sequence, cheap to compute over the directory.</summary>
    public IReadOnlyList<int> ItemPath { get; init; } = [];
}
