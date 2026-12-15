using Core.Lol.Patches;
using Data;
using Data.Aggregation;
using Data.Entities;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.IntegrationTests;

/// <summary>One stored row of a champion-pair table, in a form two runs can be compared on.</summary>
internal readonly record struct PairRow(int ChampionId, string TeamPosition, int PartnerChampionId, string PartnerPosition, string Patch, string EloBracket, int Games, int Wins);

/// <summary>One stored row of a champion-pair baseline table.</summary>
internal readonly record struct PairBaselineRow(int ChampionId, string TeamPosition, string Side, string Patch, string EloBracket, int Games, int Wins);

/// <summary>The four tables the pair pass writes.</summary>
internal sealed record PairTables(
    IReadOnlyList<PairRow> Synergies,
    IReadOnlyList<PairBaselineRow> SynergyBaselines,
    IReadOnlyList<PairRow> Opponents,
    IReadOnlyList<PairBaselineRow> OpponentBaselines);

/// <summary>
/// A deterministic corpus for the champion-pair folds, built to exercise every rule they
/// apply at once: several tracked mains on both teams of a game, a tracked account that is
/// not a main of what it played, remakes by duration and by Riot's flag, seats off the
/// canonical lanes, two seats of a team on one lane, two patches, several elo bands, and
/// matches with and without a timeline. <see cref="Expected"/> computes what the folds must
/// store from the corpus itself, independently of the fold code.
/// </summary>
internal sealed class ChampionPairCorpus
{
    private const string Platform = "KR";
    private const int Queue = 420;

    private static readonly int[] ChampionPool = [86, 64, 157, 81, 350, 122, 60, 238, 222, 412, 103, 25, 17, 99];
    private static readonly string[] Versions = ["16.4.521.123", "16.5.1"];
    private static readonly string[] Bands = ["", "MASTER", "DIAMOND", "GRANDMASTER"];

    private readonly List<Match> _matches = [];
    private readonly List<MatchParticipant> _participants = [];
    private readonly List<RiotAccount> _accounts = [];
    private readonly List<MainChampionStat> _mains = [];

    private ChampionPairCorpus()
    {
    }

    public IReadOnlyList<Match> Matches => _matches;

    /// <summary>Builds <paramref name="matchCount"/> ten-seat games from a fixed seed.</summary>
    public static ChampionPairCorpus Build(int matchCount, int seed = 2834)
    {
        var corpus = new ChampionPairCorpus();
        var random = new Random(seed);

        // Six mains, each of two champions, and one tracked account that mains nothing it plays.
        for (var i = 0; i < 7; i++)
        {
            var puuid = $"pair-corpus-{i}";
            corpus._accounts.Add(new RiotAccountBuilder().WithPlatformId(Platform).WithPuuid(puuid).WithGameName($"PairCorpus{i}").WithTagLine("KR1").Build());
            if (i < 6)
            {
                corpus._mains.Add(MainChampionStatSeed.Row(Platform, puuid, ChampionPool[i * 2]));
                corpus._mains.Add(MainChampionStatSeed.Row(Platform, puuid, ChampionPool[(i * 2) + 1]));
            }
            else
            {
                corpus._mains.Add(MainChampionStatSeed.Row(Platform, puuid, ChampionPool[0], isMain: false));
            }
        }

        for (var m = 0; m < matchCount; m++)
        {
            corpus.AddMatch(random, $"pair-corpus-{m:D4}");
        }

        return corpus;
    }

    private void AddMatch(Random random, string matchId)
    {
        var roll = random.Next(20);
        var builder = new MatchBuilder()
            .WithId(matchId)
            .WithPlatformId(Platform)
            .WithQueueId(Queue)
            .WithGameVersion(Versions[random.Next(Versions.Length)])
            .WithGameDurationSeconds(roll == 0 ? 240 : 900 + random.Next(1500))
            .WithTimelineIngested(random.Next(2) == 0);
        var match = builder.Build();
        match.EndedInEarlySurrender = roll == 1;
        _matches.Add(match);

        var champions = ChampionPool.OrderBy(_ => random.Next()).Take(10).ToArray();
        var blueWins = random.Next(2) == 0;

        for (var seat = 0; seat < 10; seat++)
        {
            var teamId = seat < 5 ? 100 : 200;
            var position = Core.Lol.Map.LanePositions.All[seat % 5];
            var positionRoll = random.Next(40);
            if (positionRoll == 0)
            {
                position = string.Empty;
            }
            else if (positionRoll == 1)
            {
                // Two seats of one team on the same lane: the dirty data the synergy rule degrades on.
                position = Core.Lol.Map.LanePositions.All[(seat + 1) % 5];
            }

            var championId = champions[seat];
            RiotAccount? account = null;
            if (random.Next(3) == 0)
            {
                account = _accounts[random.Next(_accounts.Count)];
                var mained = _mains.Where(main => main.Puuid == account.Puuid).Select(main => main.ChampionId).ToList();
                var pick = mained[random.Next(mained.Count)];
                if (random.Next(5) != 0 && !champions.Contains(pick))
                {
                    championId = pick;
                    champions[seat] = pick;
                }
            }

            _participants.Add(new MatchParticipant
            {
                MatchId = matchId,
                ParticipantId = seat + 1,
                Puuid = account?.Puuid ?? $"puuid-{matchId}-{seat + 1}",
                RiotAccountId = account?.Id,
                SummonerName = "seed",
                SummonerLevel = 100,
                ChampionId = championId,
                TeamId = teamId,
                TeamPosition = position,
                IndividualPosition = position,
                Lane = position,
                Role = "SOLO",
                Win = (teamId == 100) == blueWins,
                EloBracket = Bands[random.Next(Bands.Length)],
                ChampLevel = 16,
                Item6 = 3363,
                TrinketItemId = 3363,
                ItemEvents = [],
                SkillEvents = []
            });
        }
    }

    /// <summary>Adds the whole corpus to <paramref name="db"/>; the caller saves.</summary>
    public void AddTo(TrueMainDbContext db)
    {
        db.RiotAccounts.AddRange(_accounts);
        db.MainChampionStats.AddRange(_mains);
        db.Matches.AddRange(_matches);
        db.MatchParticipants.AddRange(_participants);
    }

    /// <summary>
    /// What the folds must store for the matches <paramref name="include"/> selects: the
    /// tracked side is a main of the champion it played, on a canonical lane, in a game that
    /// is not a remake; the paired side is any canonical seat — a teammate on another lane
    /// for synergies, any enemy for opponents. Every row is keyed on the tracked seat's band
    /// and counts the tracked player's result.
    /// </summary>
    public PairTables Expected(Func<Match, bool>? include = null)
    {
        var mains = _mains.Where(main => main.IsMain).Select(main => (main.Puuid, main.ChampionId)).ToHashSet();
        var synergies = new Dictionary<(int, string, int, string, string, string), (int Games, int Wins)>();
        var synergyBaselines = new Dictionary<(int, string, string, string, string), (int Games, int Wins)>();
        var opponents = new Dictionary<(int, string, int, string, string, string), (int Games, int Wins)>();
        var opponentBaselines = new Dictionary<(int, string, string, string, string), (int Games, int Wins)>();

        foreach (var match in _matches.Where(match => include?.Invoke(match) ?? true))
        {
            if (ChampionCohort.IsRemake(match.GameDurationSeconds, match.EndedInEarlySurrender))
            {
                continue;
            }

            var patch = PatchVersion.Normalize(match.GameVersion);
            var seats = _participants
                .Where(p => p.MatchId == match.Id && ChampionCohort.IsCanonicalPosition(p.TeamPosition))
                .ToList();

            foreach (var self in seats.Where(p => p.RiotAccountId is not null && mains.Contains((p.Puuid, p.ChampionId))))
            {
                Count(synergyBaselines, (self.ChampionId, self.TeamPosition, SynergyBaselineSide.Self, patch, self.EloBracket), self.Win);
                Count(opponentBaselines, (self.ChampionId, self.TeamPosition, OpponentBaselineSide.Self, patch, self.EloBracket), self.Win);

                foreach (var other in seats)
                {
                    if (other.TeamId == self.TeamId && other.TeamPosition != self.TeamPosition)
                    {
                        Count(synergies, (self.ChampionId, self.TeamPosition, other.ChampionId, other.TeamPosition, patch, self.EloBracket), self.Win);
                        Count(synergyBaselines, (other.ChampionId, other.TeamPosition, SynergyBaselineSide.Ally, patch, self.EloBracket), self.Win);
                    }
                    else if (other.TeamId != self.TeamId)
                    {
                        Count(opponents, (self.ChampionId, self.TeamPosition, other.ChampionId, other.TeamPosition, patch, self.EloBracket), self.Win);
                        Count(opponentBaselines, (other.ChampionId, other.TeamPosition, OpponentBaselineSide.Enemy, patch, self.EloBracket), self.Win);
                    }
                }
            }
        }

        return new PairTables(
            Pairs(synergies),
            Baselines(synergyBaselines),
            Pairs(opponents),
            Baselines(opponentBaselines));
    }

    private static void Count<TKey>(Dictionary<TKey, (int Games, int Wins)> target, TKey key, bool win)
        where TKey : notnull
    {
        var (games, wins) = target.GetValueOrDefault(key);
        target[key] = (games + 1, wins + (win ? 1 : 0));
    }

    private static List<PairRow> Pairs(Dictionary<(int, string, int, string, string, string), (int Games, int Wins)> rows)
        => Sorted(rows.Select(r => new PairRow(r.Key.Item1, r.Key.Item2, r.Key.Item3, r.Key.Item4, r.Key.Item5, r.Key.Item6, r.Value.Games, r.Value.Wins)));

    private static List<PairBaselineRow> Baselines(Dictionary<(int, string, string, string, string), (int Games, int Wins)> rows)
        => Sorted(rows.Select(r => new PairBaselineRow(r.Key.Item1, r.Key.Item2, r.Key.Item3, r.Key.Item4, r.Key.Item5, r.Value.Games, r.Value.Wins)));

    /// <summary>Reads the four tables back, in the same order <see cref="Expected"/> uses.</summary>
    public static PairTables Stored(TrueMainDbContext db)
        => new(
            Sorted(db.ChampionSynergyStats.Select(s => new PairRow(s.ChampionId, s.TeamPosition, s.PartnerChampionId, s.PartnerPosition, s.Patch, s.EloBracket, s.Games, s.Wins)).ToList()),
            Sorted(db.ChampionSynergyBaselineStats.Select(s => new PairBaselineRow(s.ChampionId, s.TeamPosition, s.Side, s.Patch, s.EloBracket, s.Games, s.Wins)).ToList()),
            Sorted(db.ChampionOpponentStats.Select(s => new PairRow(s.ChampionId, s.TeamPosition, s.OpponentChampionId, s.OpponentPosition, s.Patch, s.EloBracket, s.Games, s.Wins)).ToList()),
            Sorted(db.ChampionOpponentBaselineStats.Select(s => new PairBaselineRow(s.ChampionId, s.TeamPosition, s.Side, s.Patch, s.EloBracket, s.Games, s.Wins)).ToList()));

    private static List<T> Sorted<T>(IEnumerable<T> rows)
        where T : struct
        => [.. rows.OrderBy(row => row.ToString(), StringComparer.Ordinal)];
}
