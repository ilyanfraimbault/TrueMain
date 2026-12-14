using Core.Lol.Map;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.DataQuality;

/// <summary>
/// Lists the matches the data-quality checks flag. The per-match facts are computed in the
/// database; the cheap rule evaluation runs in memory, so each check stays independently listable.
/// </summary>
public sealed class IncompleteMatchesQueryService(TrueMainDbContext db, TimeProvider clock)
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;

    // Caps the flagged matches loaded per request, after the rule predicates ran in the database:
    // it bounds how many broken matches load, not how far back the scan looks.
    private const int CandidateScanLimit = 5000;

    /// <summary>
    /// Flagged matches grouped by issue type, paged and filterable.
    /// </summary>
    /// <param name="issue">
    /// One <see cref="DataQualityIssueType"/> name, case-insensitive; blank or unknown means all checks.
    /// </param>
    /// <param name="queueId">Restrict to one queue id; null means all queues.</param>
    /// <param name="minAgeHours">
    /// Only matches whose <c>GameStartTimeUtc</c> is at least this many hours old; null means no floor.
    /// </param>
    /// <param name="paging">The page asked for; normalised against this listing's default and cap.</param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<IncompleteMatchesReadModel> GetIncompleteMatchesAsync(
        string? issue,
        int? queueId,
        int? minAgeHours,
        PageRequest paging,
        CancellationToken ct)
    {
        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);
        var issueFilter = MatchDataQualityRules.ParseIssue(issue);
        var flagged = await FlagAsync(issueFilter, queueId, minAgeHours, ct);

        // A match tripping several checks counts once.
        var total = flagged.Count;

        var groups = BuildGroups(flagged, issueFilter, effective.Page, effective.PageSize);

        return new IncompleteMatchesReadModel
        {
            Groups = groups,
            Total = total,
            Page = effective.Page,
            PageSize = effective.PageSize,
            StaleTimelineThresholdHours = MatchDataQualityRules.StaleTimelineThresholdHours
        };
    }

    /// <summary>
    /// How many matches each check flags under the same filters, without the rows: what the
    /// panel lists its groups and totals from.
    /// </summary>
    public async Task<IncompleteMatchCountsReadModel> GetCountsAsync(
        string? issue,
        int? queueId,
        int? minAgeHours,
        CancellationToken ct)
    {
        var issueFilter = MatchDataQualityRules.ParseIssue(issue);
        var flagged = await FlagAsync(issueFilter, queueId, minAgeHours, ct);
        var issueTypes = issueFilter is { } single ? [single] : Enum.GetValues<DataQualityIssueType>();

        return new IncompleteMatchCountsReadModel
        {
            Counts =
            [
                .. issueTypes
                    .Select(type => new IncompleteMatchCountReadModel
                    {
                        IssueType = type,
                        Count = flagged.Count(match => match.Issues.Contains(type)),
                    })
                    .Where(count => count.Count > 0)
            ],
            Total = flagged.Count,
            StaleTimelineThresholdHours = MatchDataQualityRules.StaleTimelineThresholdHours
        };
    }

    /// <summary>The matches the checks in scope flag, each with every check it trips.</summary>
    private async Task<List<FlaggedMatch>> FlagAsync(
        DataQualityIssueType? issueFilter,
        int? queueId,
        int? minAgeHours,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var staleTimelineCutoff = MatchDataQualityRules.StaleTimelineCutoff(now);
        DateTime? ageCutoff = minAgeHours is > 0 ? now.AddHours(-minAgeHours.Value) : null;

        var candidates = await LoadCandidatesAsync(queueId, ageCutoff, staleTimelineCutoff, ct);

        var flagged = new List<FlaggedMatch>();
        foreach (var candidate in candidates)
        {
            var issues = MatchDataQualityRules.Evaluate(candidate, staleTimelineCutoff);
            if (issues.Count == 0)
            {
                continue;
            }

            if (issueFilter is not null && !issues.Contains(issueFilter.Value))
            {
                continue;
            }

            flagged.Add(new FlaggedMatch(candidate, issues));
        }

        return flagged;
    }

    // ---- candidate loading ---------------------------------------------------

    private async Task<IReadOnlyList<MatchSummary>> LoadCandidatesAsync(
        int? queueId,
        DateTime? ageCutoff,
        DateTime staleTimelineCutoff,
        CancellationToken ct)
    {
        // All queues by default: the queue-agnostic checks must flag matches from an unknown queue too,
        // and Evaluate already skips the profile-dependent checks for those.
        var baseQuery = db.Matches.AsNoTracking();
        if (queueId is { } requested)
        {
            baseQuery = baseQuery.Where(m => m.QueueId == requested);
        }

        if (ageCutoff is not null)
        {
            baseQuery = baseQuery.Where(m => m.GameStartTimeUtc <= ageCutoff.Value);
        }

        // Two candidate sets, each capped on its own newest-first window, then unioned. The header-only
        // checks reduce to indexed predicates, so their window holds only broken matches and an old stuck
        // one surfaces behind any number of newer healthy ones. The shape window scans the newest
        // profiled-queue matches; capped separately, it cannot crowd the header set out.
        //
        //  (a) header-flagged: missing-timeline (age-gated) OR zero-duration, queue-agnostic.
        var headerFlagged = baseQuery
            .Where(m =>
                (!m.TimelineIngested && m.GameStartTimeUtc <= staleTimelineCutoff)
                || m.GameDurationSeconds <= 0);

        //  (b) shape candidates: profiled-queue matches whose per-team shape Evaluate inspects; only
        //      profiled queues carry those rules.
        var profiledQueueIds = QueueDataQualityProfile.KnownQueueIds;
        var shapeCandidates = baseQuery
            .Where(m => profiledQueueIds.Contains(m.QueueId));

        var headerHeaders = await TakeNewestHeadersAsync(headerFlagged, ct);
        var shapeHeaders = await TakeNewestHeadersAsync(shapeCandidates, ct);

        var matchHeaders = headerHeaders
            .Concat(shapeHeaders)
            .GroupBy(m => m.Id)
            .Select(g => g.First())
            .ToList();

        if (matchHeaders.Count == 0)
        {
            return [];
        }

        var matchIds = matchHeaders.Select(m => m.Id).ToList();

        // Per-(match, team) shape grouped in the database, so the window's participant rows never load.
        var teamShapes = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId))
            .GroupBy(p => new { p.MatchId, p.TeamId })
            .Select(g => new TeamShape(
                g.Key.MatchId,
                g.Key.TeamId,
                g.Count(),
                g.Select(p => p.TeamPosition)
                    .Where(pos => pos != null && pos != "")
                    .Distinct()
                    .Count(),
                // Fewer distinct champions than participants: a champion repeats on the team.
                g.Select(p => p.ChampionId).Distinct().Count()))
            .ToListAsync(ct);

        var shapesByMatch = teamShapes
            .GroupBy(s => s.MatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return matchHeaders
            .Select(header =>
            {
                shapesByMatch.TryGetValue(header.Id, out var shapes);
                var profile = QueueDataQualityProfile.ForQueue(header.QueueId);
                return MatchSummary.From(
                    header.Id,
                    header.PlatformId,
                    header.QueueId,
                    header.GameStartTimeUtc,
                    header.GameDurationSeconds,
                    header.TimelineIngested,
                    shapes ?? [],
                    profile);
            })
            .ToList();
    }

    private static async Task<List<MatchHeader>> TakeNewestHeadersAsync(
        IQueryable<Data.Entities.Match> query,
        CancellationToken ct)
        => await query
            .OrderByDescending(m => m.GameStartTimeUtc)
            .ThenByDescending(m => m.Id)
            .Take(CandidateScanLimit)
            .Select(m => new MatchHeader(
                m.Id,
                m.PlatformId,
                m.QueueId,
                m.GameStartTimeUtc,
                m.GameDurationSeconds,
                m.TimelineIngested))
            .ToListAsync(ct);

    // ---- grouping / paging ---------------------------------------------------

    private static IReadOnlyList<DataQualityIssueGroupReadModel> BuildGroups(
        IReadOnlyList<FlaggedMatch> flagged,
        DataQualityIssueType? issueFilter,
        int page,
        int pageSize)
    {
        // Enum declaration order, for a stable group order.
        var issueTypes = issueFilter is { } single
            ? [single]
            : Enum.GetValues<DataQualityIssueType>();

        var groups = new List<DataQualityIssueGroupReadModel>();
        foreach (var issueType in issueTypes)
        {
            var matchesForIssue = flagged
                .Where(f => f.Issues.Contains(issueType))
                .OrderByDescending(f => f.Match.GameStartTimeUtc)
                .ThenByDescending(f => f.Match.MatchId, StringComparer.Ordinal)
                .ToList();

            if (matchesForIssue.Count == 0)
            {
                continue;
            }

            var sample = matchesForIssue
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => ToFlaggedReadModel(f))
                .ToList();

            groups.Add(new DataQualityIssueGroupReadModel
            {
                IssueType = issueType,
                Count = matchesForIssue.Count,
                Matches = sample
            });
        }

        return groups;
    }

    private static FlaggedMatchReadModel ToFlaggedReadModel(FlaggedMatch flagged)
    {
        var match = flagged.Match;
        return new FlaggedMatchReadModel
        {
            MatchId = match.MatchId,
            PlatformId = match.PlatformId,
            QueueId = match.QueueId,
            GameStartTimeUtc = match.GameStartTimeUtc,
            GameDurationSeconds = match.GameDurationSeconds,
            TimelineIngested = match.TimelineIngested,
            ParticipantCount = match.ParticipantCount,
            ExpectedParticipantCount = match.Profile.IsKnown ? match.Profile.ExpectedParticipants : null,
            Issues = flagged.Issues
        };
    }

    // ---- internal projections ------------------------------------------------

    private sealed record MatchHeader(
        string Id,
        string PlatformId,
        int QueueId,
        DateTime GameStartTimeUtc,
        int GameDurationSeconds,
        bool TimelineIngested);

    private sealed record FlaggedMatch(MatchSummary Match, IReadOnlyList<DataQualityIssueType> Issues);
}
