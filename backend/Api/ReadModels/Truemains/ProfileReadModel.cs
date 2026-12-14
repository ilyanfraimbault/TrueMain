using TrueMain.ReadModels.Personas;

namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// One truemain profile: identity, latest ranked snapshot, the player's main champions and a
/// position breakdown summed across those mains.
/// </summary>
public sealed record ProfileReadModel
{
    public ProfileIdentityReadModel Identity { get; init; } = new();

    /// <summary>Null when the player has no ranked snapshot yet (unranked or not refreshed).</summary>
    public ProfileRankedReadModel? Ranked { get; init; }

    public IReadOnlyList<ProfileMainChampionReadModel> Mains { get; init; }
        = Array.Empty<ProfileMainChampionReadModel>();

    /// <summary>
    /// The Truemain score of the player's top main, with its breakdown. Null when no champion is
    /// classified as a main yet: the profile hides the card rather than show a misleading zero.
    /// </summary>
    public DedicationReadModel? Dedication { get; init; }

    /// <summary>
    /// Account-level position distribution, summed across the player's main champions. Possibly
    /// empty, never null.
    /// </summary>
    public IReadOnlyList<ProfilePositionStatReadModel> Positions { get; init; }
        = Array.Empty<ProfilePositionStatReadModel>();

    /// <summary>The known player this account belongs to; null when none.</summary>
    public PersonaTagReadModel? Persona { get; init; }
}

public sealed record ProfileIdentityReadModel
{
    public string GameName { get; init; } = string.Empty;

    /// <summary>Riot tag line (Riot ID suffix). Null when the row was ingested before tag lines were stored.</summary>
    public string? TagLine { get; init; }

    public string PlatformId { get; init; } = string.Empty;

    public int ProfileIconId { get; init; }

    public int SummonerLevel { get; init; }
}

public sealed record ProfileRankedReadModel
{
    public string Tier { get; init; } = string.Empty;

    public string Division { get; init; } = string.Empty;

    public int LeaguePoints { get; init; }

    /// <summary>Wins this split (nullable when Riot's league response omitted it).</summary>
    public int? Wins { get; init; }

    /// <summary>Losses this split (nullable when Riot's league response omitted it).</summary>
    public int? Losses { get; init; }

    /// <summary>
    /// <c>wins / (wins + losses)</c> when both are present, otherwise null.
    /// </summary>
    public double? WinRate { get; init; }
}

public sealed record ProfileMainChampionReadModel
{
    public int ChampionId { get; init; }

    public int Games { get; init; }

    /// <summary>
    /// How many recent ranked matches <see cref="Games"/> was counted out of: main analysis reads a
    /// capped window per account (<c>MainAnalysis:MatchesToConsider</c>), so the profile names the
    /// denominator rather than print a count that contradicts the champion page's.
    /// </summary>
    public int SampleMatches { get; init; }

    /// <summary><c>games / total games on the account</c> as stored by the main analysis (0..1).</summary>
    public double PlayRate { get; init; }

    /// <summary>Riot team position string (uppercase, e.g. <c>MIDDLE</c>). Empty when no dominant lane.</summary>
    public string PrimaryPosition { get; init; } = string.Empty;

    public bool IsOtp { get; init; }

    /// <summary>
    /// True when the matches these figures came from have aged out of retention. The row is kept so
    /// the player stays on the leaderboard, but the UI dates it with <see cref="MeasuredAtUtc"/>
    /// rather than present it as current.
    /// </summary>
    public bool IsSampleRetired { get; init; }

    /// <summary>When the main analysis last recomputed these figures.</summary>
    public DateTime MeasuredAtUtc { get; init; }
}

public sealed record ProfilePositionStatReadModel
{
    public string Position { get; init; } = string.Empty;

    public int Games { get; init; }

    /// <summary><c>games / sum(games) across the player's mains</c> (0..1).</summary>
    public double Rate { get; init; }
}
