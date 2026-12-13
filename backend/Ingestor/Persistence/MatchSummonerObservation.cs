namespace Ingestor.Persistence;

/// <summary>The profile icon and summoner level one participant of an ingested match had when it started.</summary>
public sealed record MatchSummonerObservation(string Puuid, int ProfileIconId, int SummonerLevel, DateTime PlayedAtUtc);
