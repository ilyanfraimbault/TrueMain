namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Per-champion corpus row for the admin champions panel. <see cref="Games"/> counts
/// <c>match_participants</c> under every filter; the main/otp/extended-sample counts come from
/// <c>main_champion_stats</c>, computed per account-champion, so only the region filter applies.
/// </summary>
public sealed record ChampionStatRow
{
    public int ChampionId { get; init; }

    public long Games { get; init; }

    public int Mains { get; init; }

    public int Otps { get; init; }

    public int ExtendedSamples { get; init; }
}
