using Core.Lol.Identifiers;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Options;
using Ingestor.Persistence;
using Ingestor.Processes.Summaries;
using Ingestor.Riot;
using Ingestor.Riot.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Observability.Logging;

namespace Ingestor.Processes;

/// <summary>
/// Retires mains whose player stopped playing, and brings back the ones who returned. Also records each
/// champion's mastery points, rank and last-play time on the stat rows, the longevity half of the truemain
/// score.
/// </summary>
/// <remarks>
/// Match participation is the primary signal: match ingestion reactivates a main it sees played, and this
/// process only asks mastery about the accounts no ingested match has shown recently. For those, activity
/// is read from champion-mastery-v4 (<c>lastPlayTime</c>): one call per account, covering every champion.
/// Match history would cost a full match-v5 page per account, the budget this exists to save for mains who
/// still play.
///
/// The verdict is per champion, not per account. Rows are flagged, never deleted: a returning player is
/// reactivated by the next pass instead of going through discovery again.
/// </remarks>
[PipelineStep(JobMode.MainActivityOnly)]
public sealed class MainActivityProcess(
    ILogger<MainActivityProcess> logger,
    IRiotPlatformClient riotPlatformClient,
    IDataSessionFactory sessionFactory,
    TimeProvider timeProvider,
    IOptions<MainActivityOptions> activityOptions) : ICadencedProcess
{
    /// <summary>Saves tried before a batch whose rows keep vanishing fails.</summary>
    private const int MaxSaveAttempts = 3;

    /// <inheritdoc />
    public TimeSpan MinRunInterval => activityOptions.Value.MinRunInterval;

    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var options = activityOptions.Value;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var accounts = await LoadAccountsDueForCheckAsync(options, nowUtc, ct);
        if (accounts.Count == 0)
        {
            return new NoWorkSummary("No mains due for an activity check.", 0);
        }

        var summary = await CheckAccountsAsync(accounts, options, nowUtc, ct);

        logger.LogInformation(
            OpsEvents.MainActivityCycleCompleted,
            "Main activity summary: inactiveAfterDays={InactiveAfterDays}, checked={Checked}, deactivated={Deactivated}, reactivated={Reactivated}, failed={Failed}, skipped={Skipped}.",
            options.InactiveAfterDays,
            summary.Checked,
            summary.Deactivated,
            summary.Reactivated,
            summary.Failed,
            summary.Skipped);

        return new MainActivitySummary(
            summary.Checked,
            summary.Deactivated,
            summary.Reactivated,
            summary.Failed,
            summary.Skipped);
    }

    private async Task<IReadOnlyList<AccountKey>> LoadAccountsDueForCheckAsync(
        MainActivityOptions options,
        DateTime nowUtc,
        CancellationToken ct)
    {
        await using var session = await sessionFactory.CreateAsync(ct);
        var cutoff = options.RecheckAfterHours > 0
            ? nowUtc.AddHours(-options.RecheckAfterHours)
            : DateTime.MinValue;

        // Match ingestion stamps every main it watches play; within the activity window that answers what a
        // mastery call would, so only the unseen tail plus a once-per-window refresh of the mastery facts is selected.
        var observedSince = nowUtc.AddDays(-Math.Max(0, options.InactiveAfterDays));

        return await session.RiotAccounts
            .GetAccountsForActivityCheckAsync(cutoff, observedSince, Math.Max(1, options.BatchSize), ct);
    }

    private async Task<ActivitySummary> CheckAccountsAsync(
        IReadOnlyList<AccountKey> accounts,
        MainActivityOptions options,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var summary = new ActivitySummary();
        await using var session = await sessionFactory.CreateAsync(ct);

        // Tracked: the IsActive flips and mastery facts below are change-tracked mutations of these entities,
        // flushed once at the end. The accounts are not loaded: LastActivityCheckAtUtc is stamped set-based.
        var statsByAccount = await session.MainChampionStats.GetByAccountsAsync(accounts, ct);
        var checkedAccounts = new List<AccountKey>(accounts.Count);
        var inactiveBefore = nowUtc.AddDays(-Math.Max(0, options.InactiveAfterDays));

        foreach (var account in accounts)
        {
            ct.ThrowIfCancellationRequested();

            if (!PlatformId.TryParse(account.PlatformId, out var platformId))
            {
                // Stamped, unlike the transient mastery failure below: an unparseable platform_id is permanent, and the
                // selection is ordered by this column, so not stamping it would park the row at the head of every batch.
                checkedAccounts.Add(account);

                logger.ActivityInvalidPlatform(account.Puuid, account.PlatformId);
                summary.Skipped++;
                continue;
            }

            List<RiotChampionMasteryDto> masteries;
            try
            {
                masteries = await riotPlatformClient.GetChampionMasteriesAsync(platformId.Route, account.Puuid, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A failed mastery lookup is not evidence of inactivity: leave the account
                // untouched — including its LastActivityCheckAtUtc, so it stays at the head
                // of the selection — and retry it next run.
                logger.ActivityCheckFailed(ex, account.PlatformId, account.Puuid);
                summary.Failed++;
                continue;
            }

            var stats = statsByAccount.TryGetValue(account, out var accountStats) ? accountStats : [];
            ApplyVerdict(stats, masteries, inactiveBefore, summary);

            checkedAccounts.Add(account);
            summary.Checked++;
        }

        // One unit: a stamp never lands without its verdict.
        await using var transaction = await session.BeginTransactionAsync(ct);
        await SaveDroppingVanishedStatsAsync(session, ct);
        await session.RiotAccounts.StampLastActivityCheckAsync(checkedAccounts, nowUtc, ct);
        await transaction.CommitAsync(ct);
        return summary;
    }

    /// <summary>
    /// Saves the verdicts, dropping the stat rows deleted since the batch loaded them.
    /// The mastery calls take minutes, and main analysis removing a champion the player
    /// stopped playing, or an account invalidation, can delete a row meanwhile: its update
    /// then affects no row and EF throws, failing the whole batch. A vanished row
    /// has nothing left to update, so its entries are untracked and the rest is saved again.
    /// </summary>
    private async Task SaveDroppingVanishedStatsAsync(IDataSession session, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await session.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < MaxSaveAttempts)
            {
                foreach (var entry in ex.Entries)
                {
                    entry.State = EntityState.Detached;
                }

                logger.ActivityStatsVanished(ex.Entries.Count);
            }
        }
    }

    private static void ApplyVerdict(
        IReadOnlyCollection<MainChampionStat> stats,
        IReadOnlyCollection<RiotChampionMasteryDto> masteries,
        DateTime inactiveBefore,
        ActivitySummary summary)
    {
        var masteryByChampion = MasteryByChampion(masteries);

        foreach (var stat in stats)
        {
            // Mastery facts feed the truemain score, so every row gets them, main or not: a row promoted to main
            // later is scored at once. No entry means Riot has no record of the player on the champion: 0 points and
            // no rank, a measurement, unlike null ("not read").
            if (masteryByChampion.TryGetValue(stat.ChampionId, out var mastery))
            {
                stat.MasteryPoints = mastery.Points;
                stat.MasteryRank = mastery.Rank;
                stat.MasteryLastPlayUtc = mastery.LastPlayUtc;
            }
            else
            {
                stat.MasteryPoints = 0;
                stat.MasteryRank = null;
                stat.MasteryLastPlayUtc = null;
            }

            if (!stat.IsMain)
            {
                continue;
            }

            // No mastery entry for a champion the player is a main on means Riot has no
            // record of them playing it at all — treat it as inactive rather than as a
            // reason to keep the row forever.
            var isActive = mastery is not null && mastery.LastPlayUtc >= inactiveBefore;

            if (isActive == stat.IsActive)
            {
                continue;
            }

            stat.IsActive = isActive;
            if (isActive)
            {
                summary.Reactivated++;
            }
            else
            {
                summary.Deactivated++;
            }
        }
    }

    /// <summary>
    /// One mastery fact per champion, ranked by points (1 = the player's
    /// most-played champion ever) — the same ordering Discovery ranks its
    /// candidates by, so a seeded rank and a refreshed one mean the same thing.
    /// </summary>
    internal static Dictionary<int, ChampionMastery> MasteryByChampion(IReadOnlyCollection<RiotChampionMasteryDto> masteries)
        => masteries
            .GroupBy(mastery => mastery.ChampionId)
            .Select(group => new
            {
                ChampionId = group.Key,
                Points = group.Max(m => m.ChampionPoints),
                LastPlayUtc = DateTimeOffset.FromUnixTimeMilliseconds(group.Max(m => m.LastPlayTime)).UtcDateTime,
            })
            .OrderByDescending(entry => entry.Points)
            .ThenBy(entry => entry.ChampionId)
            .Select((entry, index) => new ChampionMastery(entry.ChampionId, entry.Points, index + 1, entry.LastPlayUtc))
            .ToDictionary(entry => entry.ChampionId);

    internal sealed record ChampionMastery(int ChampionId, long Points, int Rank, DateTime LastPlayUtc);

    private sealed class ActivitySummary
    {
        public int Checked { get; set; }
        public int Deactivated { get; set; }
        public int Reactivated { get; set; }
        public int Failed { get; set; }
        public int Skipped { get; set; }
    }
}
