using Data.Entities;

namespace Ingestor.Persistence;

public interface IMainChampionStatRepository
{
    /// <summary>
    /// Counts current active mains per (platform, champion) — the coverage signal that
    /// drives candidate scoring, the adaptive <c>IsMain</c> threshold and the per-platform
    /// intake budget.
    /// <para>
    /// Per platform, not global: champion stats are served from a cross-platform pool, but a global count says
    /// nothing about <em>where</em> the sample came from, so a champion with many EUW1 mains and one KR main
    /// would read as fully covered and the under-served region would get no scarcity signal. Sample size is a
    /// global question; coverage is a per-region one.
    /// </para>
    /// </summary>
    Task<Dictionary<(string PlatformId, int ChampionId), int>> GetMainCountsByPlatformAndChampionAsync(
        CancellationToken ct);
    Task<Dictionary<AccountKey, List<MainChampionStat>>> GetByAccountsAsync(
        IReadOnlyCollection<AccountKey> accounts,
        CancellationToken ct);

    /// <summary>
    /// Records what ingested matches say about mains: every participant played,
    /// at the game's start time, the champion it is listed on. Stamps
    /// <see cref="RiotAccount.LastSeenInMatchAtUtc"/> on accounts holding a main or already
    /// ingested once, and
    /// reactivates an inactive main row whose champion was played at or after
    /// <paramref name="activeSinceUtc"/>. Never deactivates anything: a match only ever
    /// adds evidence of activity, retiring a main stays the mastery check's call.
    /// </summary>
    Task<MatchActivityRecordResult> RecordMatchActivityAsync(
        string platformId,
        IReadOnlyCollection<MatchActivityObservation> observations,
        DateTime activeSinceUtc,
        CancellationToken ct);

    void Add(MainChampionStat stat);
    void Remove(MainChampionStat stat);
}
