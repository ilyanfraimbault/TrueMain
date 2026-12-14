using Core.Options;
using Data;
using Data.Aggregation;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.Identity;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Mains;

/// <summary>
/// Head-to-head between one Riot account and a champion's mains: win rate, KDA, CS/min and gold
/// over the same queue, patch and lane.
/// </summary>
/// <remarks>
/// Database-only: there is no on-demand Riot fetch, so an untracked player resolves to
/// <see cref="ChampionComparisonStatus.UnknownAccount"/>. Both columns are computed live from
/// <c>match_participants</c>, since CS and gold exist nowhere in the aggregates, so an unpinned
/// comparison covers the retention window.
/// </remarks>
public sealed class ChampionMainsComparisonQueryService(
    TrueMainDbContext db,
    TruemainAccountResolver resolver,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsOptions,
    IChampionReadCache cache)
{
    /// <summary>
    /// Compares one account's games on a champion against the champion's mains.
    /// <paramref name="account"/> and <paramref name="target"/> take a Riot ID as <c>Name#TAG</c> or
    /// the slug <c>Name-TAG</c>; a blank <paramref name="target"/> compares against every tracked main.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A named target is any account we hold, main of the champion or not, so a caller can measure
    /// against a rival; only the pool is the champion's cohort.
    /// </para>
    /// <para>
    /// Never throws for unknown input: an unresolvable <paramref name="account"/> yields
    /// <see cref="ReadModels.Champions.ChampionComparisonStatus.UnknownAccount"/> with no columns, an
    /// unresolvable <paramref name="target"/>
    /// <see cref="ReadModels.Champions.ChampionComparisonStatus.UnknownTarget"/> with the player's
    /// column still filled. <paramref name="scope"/> narrows both columns to its lane, when it has
    /// one, and its patch.
    /// </para>
    /// </remarks>
    public async Task<ChampionMainsComparisonResponse> GetAsync(
        ChampionScope scope,
        string? account,
        string? target,
        CancellationToken ct)
    {
        var championId = scope.ChampionId;
        var position = scope.Lane;
        var normalizedPatch = scope.Patch;

        var minGames = Math.Max(0, championsOptions.Value.MinComparisonGames);

        var playerAccount = await resolver.ResolveAsync(account, ct);
        if (playerAccount is null)
        {
            return UnknownAccount(championId, normalizedPatch, position, minGames);
        }

        var targetRequested = !string.IsNullOrWhiteSpace(target);
        var targetAccount = targetRequested ? await resolver.ResolveAsync(target, ct) : null;
        var targetMissing = targetRequested && targetAccount is null;

        // Keyed on resolved account ids, so casing variants share an entry. An unresolved target gets
        // its own token: its response holds the player column only and must never serve a pool comparison.
        var targetKey = targetAccount?.Id.ToString() ?? (targetMissing ? "unknown" : "pool");
        var cacheKey = $"champions:mains-comparison:{scope.CacheToken()}:{playerAccount.Id}:{targetKey}";
        return await cache.GetOrComputeAsync(
            cacheKey,
            token => ComputeAsync(
                championId, position, normalizedPatch, minGames,
                playerAccount, targetAccount, targetMissing, token),
            ct);
    }

    /// <summary>
    /// Both columns, once the accounts are resolved: the resolution decides the cache key, so it runs
    /// before the lookup, and this runs once per key and aggregation version however many ask.
    /// </summary>
    private async Task<ChampionMainsComparisonResponse> ComputeAsync(
        int championId,
        string? position,
        string? normalizedPatch,
        int minGames,
        TruemainAccountRef playerAccount,
        TruemainAccountRef? targetAccount,
        bool targetMissing,
        CancellationToken ct)
    {
        var queueId = (int)options.Value.QueueId;
        var playerTotals = await AggregateAsync(
            championId,
            position,
            queueId,
            normalizedPatch,
            OneAccount(playerAccount.Id),
            ct);
        var player = ToSide(playerTotals, Identity(playerAccount), minGames);

        // A named target we don't hold: return the player's side, already resolved; only the yardstick
        // is missing.
        if (targetMissing)
        {
            return new ChampionMainsComparisonResponse
            {
                ChampionId = championId,
                Patch = normalizedPatch,
                Position = position,
                MinGames = minGames,
                Status = ChampionComparisonStatus.UnknownTarget,
                Player = player,
            };
        }

        // The pool is the champion's cohort minus the account being compared: leaving it in would fold
        // its own games into its yardstick, flattering a thin pool.
        var mainsTotals = targetAccount is null
            ? await AggregateAsync(
                championId,
                position,
                queueId,
                normalizedPatch,
                ChampionCohort.Members(db, queueId, normalizedPatch)
                    .Where(p => p.RiotAccountId != playerAccount.Id),
                ct)
            : await AggregateAsync(
                championId,
                position,
                queueId,
                normalizedPatch,
                OneAccount(targetAccount.Id),
                ct);

        var mains = ToSide(mainsTotals, targetAccount is null ? null : Identity(targetAccount), minGames);

        return new ChampionMainsComparisonResponse
        {
            ChampionId = championId,
            Patch = normalizedPatch,
            Position = position,
            MinGames = minGames,
            Status = player.SampleMet && mains.SampleMet
                ? ChampionComparisonStatus.Ok
                : ChampionComparisonStatus.InsufficientSample,
            Player = player,
            Mains = mains,
        };
    }

    /// <summary>
    /// One account's rows, chosen by identity rather than by the cohort.
    /// </summary>
    private IQueryable<MatchParticipant> OneAccount(Guid accountId)
        => db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.RiotAccountId == accountId);

    /// <summary>
    /// Sums one side in a single grouped round trip. Grouping by account yields the distinct-player
    /// count; each match maps to one row per account, so re-summing in memory is exact.
    /// </summary>
    private async Task<SideTotals> AggregateAsync(
        int championId,
        string? position,
        int queueId,
        string? normalizedPatch,
        IQueryable<MatchParticipant> side,
        CancellationToken ct)
    {
        var participants = side.Where(p => p.ChampionId == championId);

        if (position is not null)
        {
            participants = participants.Where(p => p.TeamPosition == position);
        }

        var rows = await participants
            .Join(
                // Both sides count games, not remakes, so the player is measured on the same kind of game.
                ChampionCohort.Games(db, queueId, normalizedPatch),
                participant => participant.MatchId,
                match => match.Id,
                (participant, match) => new
                {
                    AccountId = participant.RiotAccountId!.Value,
                    participant.Win,
                    participant.Kills,
                    participant.Deaths,
                    participant.Assists,
                    participant.GoldEarned,
                    Cs = participant.TotalMinionsKilled + participant.NeutralMinionsKilled,
                    match.GameDurationSeconds,
                })
            .GroupBy(x => x.AccountId)
            .Select(g => new
            {
                Games = g.Count(),
                Wins = g.Sum(x => x.Win ? 1 : 0),
                Kills = g.Sum(x => (long)x.Kills),
                Deaths = g.Sum(x => (long)x.Deaths),
                Assists = g.Sum(x => (long)x.Assists),
                Gold = g.Sum(x => (long)x.GoldEarned),
                Cs = g.Sum(x => (long)x.Cs),
                DurationSeconds = g.Sum(x => (long)x.GameDurationSeconds),
            })
            .ToListAsync(ct);

        return new SideTotals(
            Players: rows.Count,
            Games: rows.Sum(r => r.Games),
            Wins: rows.Sum(r => r.Wins),
            Kills: rows.Sum(r => r.Kills),
            Deaths: rows.Sum(r => r.Deaths),
            Assists: rows.Sum(r => r.Assists),
            Gold: rows.Sum(r => r.Gold),
            Cs: rows.Sum(r => r.Cs),
            DurationSeconds: rows.Sum(r => r.DurationSeconds));
    }

    /// <summary>
    /// The columnless response for an account we don't hold. Uncached: the lookup is one indexed
    /// equality, and a cached negative would keep a freshly ingested account unknown.
    /// </summary>
    private static ChampionMainsComparisonResponse UnknownAccount(
        int championId,
        string? patch,
        string? position,
        int minGames) => new()
        {
            ChampionId = championId,
            Patch = patch,
            Position = position,
            MinGames = minGames,
            Status = ChampionComparisonStatus.UnknownAccount,
        };

    private static ProfileIdentityReadModel Identity(TruemainAccountRef account) => new()
    {
        GameName = account.GameName,
        TagLine = account.TagLine,
        PlatformId = account.PlatformId,
        ProfileIconId = account.ProfileIconId,
        SummonerLevel = account.SummonerLevel,
    };

    private static ChampionComparisonSideReadModel ToSide(
        SideTotals totals,
        ProfileIdentityReadModel? identity,
        int minGames)
    {
        var games = totals.Games;
        // Summed durations, not games × average length: long games must weigh proportionally.
        var minutes = totals.DurationSeconds / 60d;

        return new ChampionComparisonSideReadModel
        {
            Identity = identity,
            Players = totals.Players,
            Games = games,
            Wins = totals.Wins,
            WinRate = RateMath.Rate(totals.Wins, games),
            Kills = Per(totals.Kills, games),
            Deaths = Per(totals.Deaths, games),
            Assists = Per(totals.Assists, games),
            Kda = RateMath.Kda(totals.Kills, totals.Deaths, totals.Assists, games),
            CsPerMin = Per(totals.Cs, minutes),
            GoldPerMin = Per(totals.Gold, minutes),
            GoldPerGame = Per(totals.Gold, games),
            SampleMet = games > 0 && games >= minGames,
        };
    }

    private static double Per(long total, double denominator)
        => denominator <= 0 ? 0d : total / denominator;

    /// <summary>Raw sums for one column, before any per-game / per-minute division.</summary>
    private sealed record SideTotals(
        int Players,
        int Games,
        int Wins,
        long Kills,
        long Deaths,
        long Assists,
        long Gold,
        long Cs,
        long DurationSeconds);
}
