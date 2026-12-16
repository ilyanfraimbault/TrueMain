using Data.Entities;

namespace TrueMain.TestKit.EntityBuilders;

/// <summary>
/// Fluent <see cref="RiotAccount"/> builder. Its defaults are a resolved, freshly created
/// KR account; a test that depends on a field (an unresolved Riot ID, a timestamp the
/// pipeline orders by) sets it explicitly. Extend this builder instead of re-declaring a
/// local account factory.
/// </summary>
public sealed class RiotAccountBuilder
{
    private Guid _id = Guid.NewGuid();
    private string _platformId = "KR";
    private string _puuid = "puuid-" + Guid.NewGuid().ToString("N")[..8];
    private string _gameName = "TestSummoner";
    private string? _tagLine = "KR1";
    private string? _summonerId;
    private int _profileIconId;
    private int _summonerLevel;
    private DateTime _createdAtUtc = DateTime.UtcNow;
    private DateTime _updatedAtUtc = DateTime.UtcNow;
    private DateTime? _lastProfileSyncAtUtc;
    private DateTime? _lastRankSyncAtUtc;
    private DateTime? _lastMainCalcAtUtc;
    private DateTime? _lastMatchIngestAtUtc;
    private int? _ladderGames;
    private int? _ladderGamesAtLastIngest;
    private DateTime? _lastActivityCheckAtUtc;
    private DateTime? _summonerObservedAtUtc;
    private MatchIngestStatus _matchIngestStatus = MatchIngestStatus.Idle;
    private DateTime? _matchIngestClaimedAtUtc;
    private RiotAccountStatus _status = RiotAccountStatus.Active;

    public RiotAccountBuilder WithId(Guid id) { _id = id; return this; }
    public RiotAccountBuilder WithPlatformId(string platformId) { _platformId = platformId; return this; }
    public RiotAccountBuilder WithPuuid(string puuid) { _puuid = puuid; return this; }
    public RiotAccountBuilder WithGameName(string gameName) { _gameName = gameName; return this; }
    public RiotAccountBuilder WithTagLine(string? tagLine) { _tagLine = tagLine; return this; }

    /// <summary>
    /// An account summoner-v4 inserted before account-v1 resolved its Riot ID: an empty
    /// game name and no tag line, the shape the Riot ID refresh selects.
    /// </summary>
    public RiotAccountBuilder WithoutRiotId() { _gameName = string.Empty; _tagLine = null; return this; }

    public RiotAccountBuilder WithSummonerId(string? summonerId) { _summonerId = summonerId; return this; }
    public RiotAccountBuilder WithProfileIconId(int profileIconId) { _profileIconId = profileIconId; return this; }
    public RiotAccountBuilder WithSummonerLevel(int summonerLevel) { _summonerLevel = summonerLevel; return this; }
    public RiotAccountBuilder WithCreatedAtUtc(DateTime value) { _createdAtUtc = value; return this; }
    public RiotAccountBuilder WithUpdatedAtUtc(DateTime value) { _updatedAtUtc = value; return this; }

    /// <summary>Sets <see cref="RiotAccount.CreatedAtUtc"/> and <see cref="RiotAccount.UpdatedAtUtc"/> to the same instant.</summary>
    public RiotAccountBuilder WithTimestamps(DateTime value) { _createdAtUtc = value; _updatedAtUtc = value; return this; }

    public RiotAccountBuilder WithLastProfileSyncAtUtc(DateTime? value) { _lastProfileSyncAtUtc = value; return this; }
    public RiotAccountBuilder WithLastRankSyncAtUtc(DateTime? value) { _lastRankSyncAtUtc = value; return this; }
    public RiotAccountBuilder WithLastMainCalcAtUtc(DateTime? value) { _lastMainCalcAtUtc = value; return this; }
    public RiotAccountBuilder WithLastMatchIngestAtUtc(DateTime? value) { _lastMatchIngestAtUtc = value; return this; }
    public RiotAccountBuilder WithLadderGames(int? value) { _ladderGames = value; return this; }
    public RiotAccountBuilder WithLadderGamesAtLastIngest(int? value) { _ladderGamesAtLastIngest = value; return this; }
    public RiotAccountBuilder WithLastActivityCheckAtUtc(DateTime? value) { _lastActivityCheckAtUtc = value; return this; }
    public RiotAccountBuilder WithSummonerObservedAtUtc(DateTime? value) { _summonerObservedAtUtc = value; return this; }
    public RiotAccountBuilder WithMatchIngestStatus(MatchIngestStatus status) { _matchIngestStatus = status; return this; }
    public RiotAccountBuilder WithMatchIngestClaimedAtUtc(DateTime? value) { _matchIngestClaimedAtUtc = value; return this; }
    public RiotAccountBuilder WithStatus(RiotAccountStatus status) { _status = status; return this; }

    public RiotAccount Build() => new()
    {
        Id = _id,
        PlatformId = _platformId,
        Puuid = _puuid,
        GameName = _gameName,
        TagLine = _tagLine,
        SummonerId = _summonerId,
        ProfileIconId = _profileIconId,
        SummonerLevel = _summonerLevel,
        CreatedAtUtc = _createdAtUtc,
        UpdatedAtUtc = _updatedAtUtc,
        LastProfileSyncAtUtc = _lastProfileSyncAtUtc,
        LastRankSyncAtUtc = _lastRankSyncAtUtc,
        LastMainCalcAtUtc = _lastMainCalcAtUtc,
        LastMatchIngestAtUtc = _lastMatchIngestAtUtc,
        LadderGames = _ladderGames,
        LadderGamesAtLastIngest = _ladderGamesAtLastIngest,
        LastActivityCheckAtUtc = _lastActivityCheckAtUtc,
        SummonerObservedAtUtc = _summonerObservedAtUtc,
        MatchIngestStatus = _matchIngestStatus,
        MatchIngestClaimedAtUtc = _matchIngestClaimedAtUtc,
        Status = _status,
    };
}
