namespace Core.Lol.Performance;

/// <summary>One participant's score plus the tiebreakers used to order the match.</summary>
public sealed record MatchPerformanceEntry
{
    public int ParticipantId { get; init; }

    public bool Win { get; init; }

    /// <summary>The 0–100 score from <see cref="PerformanceScore.Compute"/>.</summary>
    public int Score { get; init; }

    public int Kills { get; init; }

    public int Deaths { get; init; }

    public int Assists { get; init; }
}

/// <summary>Where one participant landed in the match's performance ranking.</summary>
public sealed record MatchPerformancePlacement
{
    public int ParticipantId { get; init; }

    /// <summary>The 0–100 score this placement was derived from.</summary>
    public int Score { get; init; }

    /// <summary>1-based rank of this participant's score within the match (1 = best of all 10).</summary>
    public int Placement { get; init; }

    /// <summary>True for the single best-scoring participant on the winning side.</summary>
    public bool IsMvp { get; init; }

    /// <summary>True for the single best-scoring participant on the losing side.</summary>
    public bool IsAce { get; init; }
}

/// <summary>
/// Turns one match's <see cref="PerformanceScore"/> values into a strict 1..N placement plus the
/// MVP / ACE accolades, independent of the entries' order.
/// <para>Order: score desc, takedowns (<c>kills + assists</c>) desc, deaths asc, then participant
/// id asc, so equal scores still get distinct, stable placements.</para>
/// <para><b>MVP</b> is the best-placed winner, <b>ACE</b> the best-placed loser; neither exists for
/// a side with no participants.</para>
/// </summary>
public static class MatchPerformanceRanker
{
    public static IReadOnlyDictionary<int, MatchPerformancePlacement> Rank(
        IEnumerable<MatchPerformanceEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var ordered = entries
            .OrderByDescending(e => e.Score)
            .ThenByDescending(e => e.Kills + e.Assists)
            .ThenBy(e => e.Deaths)
            .ThenBy(e => e.ParticipantId)
            .ToList();

        var mvpParticipantId = ordered.FirstOrDefault(e => e.Win)?.ParticipantId;
        var aceParticipantId = ordered.FirstOrDefault(e => !e.Win)?.ParticipantId;

        var placements = new Dictionary<int, MatchPerformancePlacement>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var entry = ordered[i];
            placements[entry.ParticipantId] = new MatchPerformancePlacement
            {
                ParticipantId = entry.ParticipantId,
                Score = entry.Score,
                Placement = i + 1,
                IsMvp = entry.ParticipantId == mvpParticipantId,
                IsAce = entry.ParticipantId == aceParticipantId,
            };
        }

        return placements;
    }
}
