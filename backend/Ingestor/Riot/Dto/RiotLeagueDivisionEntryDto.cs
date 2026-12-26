using System.Text.Json.Serialization;

namespace Ingestor.Riot.Dto;

/// <summary>
/// Riot's <c>LeagueEntryDTO</c>: one account's standing in one ranked queue, as league-v4 returns
/// it both by PUUID (the account is known, the tier is the answer) and per division of the
/// paginated <c>entries/{queue}/{tier}/{division}</c> ladder (the tier is known, the account is the
/// answer).
/// </summary>
/// <remarks>
/// Distinct from <see cref="RiotLeagueEntryDto"/>, the apex <c>LeagueItemDTO</c>, which carries no
/// tier of its own because its parent league list holds it.
/// </remarks>
public sealed record RiotLeagueDivisionEntryDto
{
    [JsonPropertyName("puuid")]
    public string? Puuid { get; init; }

    [JsonPropertyName("queueType")]
    public string? QueueType { get; init; }

    [JsonPropertyName("tier")]
    public string? Tier { get; init; }

    [JsonPropertyName("rank")]
    public string? Rank { get; init; }

    [JsonPropertyName("leaguePoints")]
    public int LeaguePoints { get; init; }

    [JsonPropertyName("wins")]
    public int Wins { get; init; }

    [JsonPropertyName("losses")]
    public int Losses { get; init; }
}
