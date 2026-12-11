using Core.Lol.Ranking;
using Core.Options;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.ReadModels.Personas;
using TrueMain.ReadModels.Truemains;
using TrueMain.RequestLogging;
using TrueMain.Services.Personas;
using TrueMain.Services.Truemains.Identity;
using TrueMain.Services.Truemains.Leaderboard;

namespace TrueMain.Services.Truemains.Profile;

public interface IProfileQueryService
{
    /// <summary>
    /// Returns the truemain profile payload for <paramref name="nameTag"/>
    /// (<c>gameName-tagLine</c>). Returns <c>null</c> when the name tag is
    /// malformed or no Riot account matches — the controller maps that to
    /// 404.
    /// </summary>
    Task<ProfileReadModel?> GetAsync(string nameTag, CancellationToken ct);
}

public sealed class ProfileQueryService(
    TruemainAccountResolver resolver,
    IDbContextFactory<TrueMainDbContext> dbFactory,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    ILogger<ProfileQueryService> logger,
    TimeProvider clock) : IProfileQueryService
{
    // Shared with the leaderboard so both views derive a player's mains from the
    // same top-N slice (see MainChampionsPolicy / #521).
    private const int MainChampionsCap = MainChampionsPolicy.Cap;
    private const string Surface = "truemain-profile";

    // Private DTOs used to carry query results out of factory-owned contexts.
    private sealed record SnapshotDto(
        RankTier Tier,
        RankDivision Division,
        int LeaguePoints,
        int? Wins,
        int? Losses);

    private sealed record MainDto(
        int ChampionId,
        int ChampionMatches,
        int TotalMatches,
        double PlayRate,
        string PrimaryPosition,
        bool IsOtp,
        bool IsSampleRetired,
        DateTime CalculatedAtUtc,
        List<PositionStat> PositionBreakdown);

    public async Task<ProfileReadModel?> GetAsync(string nameTag, CancellationToken ct)
    {
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        // snapshot, mains and dedication are all keyed on the resolved account
        // but are otherwise independent of each other, so they can run
        // concurrently. A single DbContext is not thread-safe, so each
        // concurrent branch gets its own short-lived context created from the
        // factory.
        var snapshotTask = FetchSnapshotAsync(account.Id, ct);
        var mainsTask = FetchMainsAsync(account.PlatformId, account.Puuid, ct);
        var dedicationTask = FetchDedicationAsync(account.Id, ct);
        var personaTask = FetchPersonaAsync(account.Id, ct);

        await Task.WhenAll(snapshotTask, mainsTask, dedicationTask, personaTask);

        var snapshot = await snapshotTask;
        var mains = await mainsTask;
        var dedication = await dedicationTask;

        // Aggregate position breakdown across the top mains. The per-champion
        // entries already sum to that champion's games, so summing the
        // Games across mains gives a fair "where did this player play"
        // distribution scoped to the cards we're showing — not the
        // account's full lifetime, which would over-weight off-role pool
        // champions the analysis chose to drop.
        // Deterministic ordinal tiebreak on Position after Games so the primary
        // lane (this list's first entry, shown by ProfilePositionBreakdown.vue)
        // is stable across requests on an exact games tie — and, crucially,
        // resolves the same way as the leaderboard's MainPositions.Compute so a
        // player's primary/secondary never disagrees between the two views (#521).
        var positionSums = mains
            .SelectMany(m => m.PositionBreakdown)
            .Where(p => !string.IsNullOrWhiteSpace(p.Position))
            .GroupBy(p => p.Position)
            .Select(g => new { Position = g.Key, Games = g.Sum(x => x.Games) })
            .OrderByDescending(p => p.Games)
            .ThenBy(p => p.Position, StringComparer.Ordinal)
            .ToList();

        var totalPositionGames = positionSums.Sum(p => p.Games);

        var positions = positionSums
            .Select(p => new ProfilePositionStatReadModel
            {
                Position = p.Position,
                Games = p.Games,
                Rate = RateMath.Rate(p.Games, totalPositionGames),
            })
            .ToList();

        var ranked = snapshot is null
            ? null
            : new ProfileRankedReadModel
            {
                Tier = snapshot.Tier.ToRiotName(),
                Division = snapshot.Division.ToRiotName(),
                LeaguePoints = snapshot.LeaguePoints,
                Wins = snapshot.Wins,
                Losses = snapshot.Losses,
                WinRate = RateMath.WinRate(snapshot.Wins, snapshot.Losses),
            };

        logger.LogInformation(
            "{Surface} nameTag={NameTag} account_id={AccountId} mains={MainCount} ranked={Ranked} dedication={Dedication}",
            Surface,
            LogValue.SingleLine(nameTag),
            account.Id,
            mains.Count,
            ranked is null ? "none" : ranked.Tier,
            dedication?.Score);

        return new ProfileReadModel
        {
            Identity = new ProfileIdentityReadModel
            {
                GameName = account.GameName,
                TagLine = account.TagLine,
                PlatformId = account.PlatformId,
                ProfileIconId = account.ProfileIconId,
                SummonerLevel = account.SummonerLevel,
            },
            Ranked = ranked,
            Mains = mains
                .Select(m => new ProfileMainChampionReadModel
                {
                    ChampionId = m.ChampionId,
                    Games = m.ChampionMatches,
                    SampleMatches = m.TotalMatches,
                    PlayRate = m.PlayRate,
                    PrimaryPosition = m.PrimaryPosition,
                    IsOtp = m.IsOtp,
                    IsSampleRetired = m.IsSampleRetired,
                    MeasuredAtUtc = m.CalculatedAtUtc,
                })
                .ToList(),
            Dedication = dedication,
            Positions = positions,
            Persona = await personaTask,
        };
    }

    private async Task<SnapshotDto?> FetchSnapshotAsync(Guid accountId, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        return await ctx.RankSnapshots
            .AsNoTracking()
            .Where(s => s.RiotAccountId == accountId)
            .OrderByDescending(s => s.CapturedAtUtc)
            .Select(s => new SnapshotDto(s.Tier, s.Division, s.LeaguePoints, s.Wins, s.Losses))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Dedication score for the player's signature champion (their top main).
    /// Null when no champion is classified as a main — the card is hidden then,
    /// because a 0 would read as "measured and found wanting" rather than "not
    /// measured yet".
    /// </summary>
    private async Task<PersonaTagReadModel?> FetchPersonaAsync(Guid accountId, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        var personas = await PersonaTags.FetchAsync(ctx, [accountId], ct);
        return personas.GetValueOrDefault(accountId);
    }

    private async Task<DedicationReadModel?> FetchDedicationAsync(Guid accountId, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        // No champion filter: the profile always scores the player's own top
        // main. The clock's now is the recency reference — the score is a
        // read-time projection, so it ages between two requests by design.
        var byAccount = await MainDedication.FetchAsync(
            ctx,
            [accountId],
            championId: null,
            clock.GetUtcNow().UtcDateTime,
            mainAnalysisOptions.Value.PlayRateFloor,
            ct);
        return byAccount.GetValueOrDefault(accountId);
    }

    private async Task<List<MainDto>> FetchMainsAsync(string platformId, string puuid, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        // The repository's helper is keyed on (platformId, puuid) — we
        // intentionally use the same identity here instead of RiotAccountId
        // because that's the natural key the ingestor writes against.
        return await ctx.MainChampionStats
            .AsNoTracking()
            .Where(m => m.PlatformId == platformId && m.Puuid == puuid && m.IsMain)
            .OrderByDescending(m => m.PlayRate)
            .ThenByDescending(m => m.ChampionMatches)
            .Take(MainChampionsCap)
            .Select(m => new MainDto(
                m.ChampionId,
                m.ChampionMatches,
                m.TotalMatches,
                m.PlayRate,
                m.PrimaryPosition,
                m.IsOtp,
                m.IsSampleRetired,
                m.CalculatedAtUtc,
                m.PositionBreakdown))
            .ToListAsync(ct);
    }
}
