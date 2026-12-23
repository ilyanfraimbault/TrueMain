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

public sealed class ProfileQueryService(
    TruemainAccountResolver resolver,
    IDbContextFactory<TrueMainDbContext> dbFactory,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    ILogger<ProfileQueryService> logger,
    TimeProvider clock)
{
    // Shared with the leaderboard, so both derive a player's mains from the same top-N slice.
    private const int MainChampionsCap = MainChampionsPolicy.Cap;
    private const string Surface = "truemain-profile";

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

    /// <summary>
    /// The profile of <paramref name="nameTag"/> (<c>gameName-tagLine</c>), or <c>null</c> when the
    /// name tag is malformed or no account matches (404).
    /// </summary>
    public async Task<ProfileReadModel?> GetAsync(string nameTag, CancellationToken ct)
    {
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        // Snapshot, mains and dedication are independent, so they run concurrently, each on its own
        // short-lived context (a DbContext is not thread-safe).
        var snapshotTask = FetchSnapshotAsync(account.Id, ct);
        var mainsTask = FetchMainsAsync(account.PlatformId, account.Puuid, ct);
        var dedicationTask = FetchDedicationAsync(account.Id, ct);
        var personaTask = FetchPersonaAsync(account.Id, ct);

        await Task.WhenAll(snapshotTask, mainsTask, dedicationTask, personaTask);

        var snapshot = await snapshotTask;
        var mains = await mainsTask;
        var dedication = await dedicationTask;

        // Position shares across the top mains shown, not the account's lifetime, which would over-weight
        // off-role pool champions the analysis dropped. The Position tiebreak keeps the primary lane stable
        // on a games tie and resolves like the leaderboard's MainPositions.Compute, so the two views agree.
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
    /// Dedication score of the player's top main. Null when no champion is a main: the card is hidden,
    /// because a 0 would read as "measured and found wanting".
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
        // No champion filter: the profile scores the player's own top main. The score is a read-time
        // projection, so it ages between two requests by design.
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
        // Keyed on (platformId, puuid), the natural key the ingestor writes against, like the repository
        // helper.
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
