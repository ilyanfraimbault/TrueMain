namespace Core.Lol.Lane;

/// <summary>How a lane stood at the 15-minute mark.</summary>
public enum LaneStanding
{
    /// <summary>Inside the threshold band — decided by neither side.</summary>
    Even,

    /// <summary>Ahead by more than the threshold.</summary>
    Won,

    /// <summary>Behind by more than the threshold.</summary>
    Lost,
}

/// <summary>
/// What "the lane was won" means, in one place: the ingestor's site-wide counters and the API's
/// live pass over a composition's games must not drift, or the champion page and the matchup tool
/// would mean different things by a lane win rate.
/// </summary>
public static class LaneOutcomeRules
{
    /// <summary>
    /// Gold gap at 15 minutes past which a lane counts as decided: roughly two camps or a wave and a
    /// half, so a genuinely won lane clears it and one lucky trade does not.
    /// </summary>
    /// <remarks>
    /// A constant both consumers read, not an option: overriding one side's would split the champion
    /// page from the matchup tool. A change re-defines the stored counters, so it is a code change on
    /// purpose.
    /// </remarks>
    public const int GoldLeadThreshold = 300;

    /// <summary>
    /// Judges one lane from the champion's signed gold gap. A threshold makes three outcomes: the band
    /// in the middle belongs in neither counter, and folding it into losses would print "lane lost"
    /// where nothing happened. Strict comparison, so exactly ±threshold is even.
    /// </summary>
    public static LaneStanding Judge(int goldDiff, int threshold)
    {
        if (goldDiff > threshold)
        {
            return LaneStanding.Won;
        }

        return goldDiff < -threshold ? LaneStanding.Lost : LaneStanding.Even;
    }
}
