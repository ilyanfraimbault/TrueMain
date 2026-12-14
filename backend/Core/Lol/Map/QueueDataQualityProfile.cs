namespace Core.Lol.Map;

/// <summary>
/// Per-queue expectations of the data-quality checks. Match data is shaped differently per queue,
/// so one hard-coded "10 players, 5 lanes" rule would flood the other queues with false positives:
/// this records the participant count, whether <c>TeamPosition</c> means anything (not on ARAM or
/// Arena), and the team count. An undescribed queue gets <see cref="Unknown"/>, which disables
/// every count and position rule; the queue-agnostic checks still apply.
/// </summary>
public sealed record QueueDataQualityProfile
{
    /// <summary>Total participant rows a complete match in this queue should have.</summary>
    public required int ExpectedParticipants { get; init; }

    /// <summary>
    /// Number of teams the queue splits players into (2 for SR/ARAM). Per-team
    /// participant count is <see cref="ExpectedParticipants"/> / this.
    /// </summary>
    public required int TeamCount { get; init; }

    /// <summary>
    /// True when <c>TeamPosition</c> carries a real lane assignment (only the
    /// 5v5 Summoner's Rift queues). When false the missing-position and
    /// duplicate-champion-per-team checks are skipped for this queue.
    /// </summary>
    public required bool HasLanes { get; init; }

    /// <summary>True when this queue is described (not the unknown fallback).</summary>
    public bool IsKnown { get; init; } = true;

    /// <summary>The two Summoner's Rift / ARAM team ids.</summary>
    public static readonly IReadOnlyList<int> StandardTeamIds = [100, 200];

    /// <summary>
    /// Fallback for a queue id we don't have a profile for: no participant-count
    /// or position expectations, so only the queue-agnostic checks apply.
    /// </summary>
    public static readonly QueueDataQualityProfile Unknown = new()
    {
        ExpectedParticipants = 0,
        TeamCount = 0,
        HasLanes = false,
        IsKnown = false
    };

    // Shared by every SR queue as one instance. Declared before Profiles so the dictionary
    // initialiser, which runs in textual order, sees the value.
    private static readonly QueueDataQualityProfile SummonersRift5v5 = new()
    {
        ExpectedParticipants = 10,
        TeamCount = 2,
        HasLanes = true
    };

    private static readonly IReadOnlyDictionary<int, QueueDataQualityProfile> Profiles =
        new Dictionary<int, QueueDataQualityProfile>
        {
            [(int)LolQueueId.RankedSoloDuo] = SummonersRift5v5,
            [(int)LolQueueId.Normal] = SummonersRift5v5,
            [(int)LolQueueId.RankedFlex] = SummonersRift5v5,
            [(int)LolQueueId.Clash] = SummonersRift5v5,
            // Ten players on two teams, but no lane assignment.
            [(int)LolQueueId.Aram] = new QueueDataQualityProfile
            {
                ExpectedParticipants = 10,
                TeamCount = 2,
                HasLanes = false
            }
        };

    /// <summary>
    /// Resolve the profile for a Riot queue id, or <see cref="Unknown"/> if the
    /// queue isn't one the pipeline describes.
    /// </summary>
    public static QueueDataQualityProfile ForQueue(int queueId)
        => Profiles.TryGetValue(queueId, out var profile) ? profile : Unknown;

    /// <summary>The queue ids that have a profile (i.e. support count/position rules).</summary>
    public static readonly IReadOnlyCollection<int> KnownQueueIds = Profiles.Keys.ToArray();
}
