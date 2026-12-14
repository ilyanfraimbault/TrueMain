using Core.Lol.Map;

namespace TrueMain.Services.Champions.Draft;

/// <summary>
/// How often a champion is played in each lane, as a probability over the five lanes. An unseen
/// champion carries an empty map and the solver treats every lane as equally likely for it.
/// </summary>
public sealed record LanePrior
{
    public required int ChampionId { get; init; }

    /// <summary>P(lane | champion), keyed by Riot team position.</summary>
    public required IReadOnlyDictionary<string, double> ByLane { get; init; }

    /// <summary>
    /// Games the prior rests on. Zero means a uniform prior, which the caller must be able to tell
    /// apart from a confident spread.
    /// </summary>
    public required int Games { get; init; }
}

/// <summary>One champion placed in one lane, with how sure we are.</summary>
public sealed record LaneAssignment
{
    public required int ChampionId { get; init; }
    public required string Position { get; init; }

    /// <summary>
    /// 0..1, from how much worse the draft reads if this champion moves elsewhere, not from its own
    /// play rate, which says nothing about whether another champion wanted the same lane.
    /// </summary>
    public required double Confidence { get; init; }

    /// <summary>True when the caller pinned this slot; then confidence is 1.</summary>
    public required bool Pinned { get; init; }
}

/// <summary>
/// Places the enemy champions into lanes.
/// </summary>
/// <remarks>
/// <para>
/// An assignment problem, not five independent arg-maxes: those collide (two MIDDLE, no JUNGLE)
/// and attribute our lane opponent to the wrong player, the one answer the draft panel exists to
/// give.
/// </para>
/// <para>
/// Every placement is enumerated rather than solved with the Hungarian algorithm: five lanes
/// give at most 120, so enumeration is exact, cheap and obviously correct, where a hand-written
/// Hungarian's bugs are silent (a plausible wrong lane, not a crash).
/// </para>
/// </remarks>
public static class LaneAssignmentSolver
{
    /// <summary>
    /// Floor on any lane's probability. Without it a champion never seen in a lane contributes
    /// log(0), and one off-meta pick would force every other champion into a worse lane.
    /// </summary>
    private const double MinimumLaneProbability = 1e-4;

    /// <summary>
    /// Placements closer than this are equally good, and the tie goes to what is already on screen:
    /// the panel re-solves on each pick, and one that reshuffles while read against a timer is worse
    /// than one slightly wrong.
    /// </summary>
    private const double ScoreTieEpsilon = 1e-9;

    /// <summary>
    /// Place <paramref name="championIds"/> into lanes.
    /// </summary>
    /// <param name="championIds">
    /// The champions picked or hovered so far; fewer than five is the normal case.
    /// </param>
    /// <param name="priors">Lane priors, by champion id. A champion with no entry gets a uniform prior.</param>
    /// <param name="pinned">
    /// Lanes the user corrected by hand, by champion id. Hard constraints: the rest is placed around
    /// them, so one correction can fix several slots.
    /// </param>
    /// <param name="previous">
    /// The placement on screen, by champion id, used only to break ties. Null on the first solve.
    /// </param>
    public static IReadOnlyList<LaneAssignment> Solve(
        IReadOnlyList<int> championIds,
        IReadOnlyDictionary<int, LanePrior> priors,
        IReadOnlyDictionary<int, string>? pinned = null,
        IReadOnlyDictionary<int, string>? previous = null)
    {
        var champions = championIds.Distinct().ToList();
        if (champions.Count == 0)
        {
            return [];
        }

        // A pin outlives the pick it was made on (an enemy un-hovers, the client still sends it) and
        // must not take the other pins down with it: only pins on drafted champions count.
        pinned = (pinned ?? new Dictionary<int, string>())
            .Where(pin => champions.Contains(pin.Key))
            .ToDictionary(pin => pin.Key, pin => pin.Value);

        var lanes = LanePositions.All;
        var placements = EnumeratePlacements(champions, lanes, pinned);
        if (placements.Count == 0)
        {
            // Contradictory pins (two on one lane): drop them rather than return nothing, since an unpinned
            // answer is still useful.
            placements = EnumeratePlacements(champions, lanes, new Dictionary<int, string>());
            pinned = new Dictionary<int, string>();
        }

        if (placements.Count == 0)
        {
            // More champions than lanes: no placement to score.
            return [];
        }

        var scored = placements
            .Select(placement => (placement, score: Score(placement, priors)))
            .ToList();

        var bestScore = scored.Max(entry => entry.score);
        var best = scored
            .Where(entry => entry.score >= bestScore - ScoreTieEpsilon)
            .OrderByDescending(entry => AgreementWithPrevious(entry.placement, previous))
            .ThenByDescending(entry => entry.score)
            .First()
            .placement;

        return champions
            .Select(championId => new LaneAssignment
            {
                ChampionId = championId,
                Position = best[championId],
                Pinned = pinned.ContainsKey(championId),
                Confidence = pinned.ContainsKey(championId)
                    ? 1d
                    : ConfidenceFor(championId, best[championId], bestScore, scored),
            })
            .ToList();
    }

    /// <summary>
    /// For each champion, the probability it plays <paramref name="lane"/>, summed over every
    /// placement weighted by its likelihood. The remainder up to 1 is the chance nobody on the board
    /// plays that lane yet.
    /// </summary>
    /// <remarks>
    /// <see cref="Solve"/> keeps the best placement, right for drawing the board but wrong for
    /// scoring a matchup, where a coin-flip confidence would bet everything on one reading. A pinned
    /// champion is in its lane with certainty.
    /// </remarks>
    public static IReadOnlyDictionary<int, double> LaneOccupancy(
        IReadOnlyList<int> championIds,
        IReadOnlyDictionary<int, LanePrior> priors,
        string lane,
        IReadOnlyDictionary<int, string>? pinned = null)
    {
        var champions = championIds.Distinct().ToList();
        if (champions.Count == 0)
        {
            return new Dictionary<int, double>();
        }

        var pins = (pinned ?? new Dictionary<int, string>())
            .Where(pin => champions.Contains(pin.Key))
            .ToDictionary(pin => pin.Key, pin => pin.Value);
        var placements = EnumeratePlacements(champions, LanePositions.All, pins);
        if (placements.Count == 0)
        {
            placements = EnumeratePlacements(champions, LanePositions.All, new Dictionary<int, string>());
        }

        if (placements.Count == 0)
        {
            return new Dictionary<int, double>();
        }

        var scored = placements.Select(placement => (placement, score: Score(placement, priors))).ToList();
        var best = scored.Max(entry => entry.score);
        // Normalised in log space against the best placement, so many small likelihoods do not underflow
        // to zero together.
        var weights = scored.Select(entry => (entry.placement, weight: Math.Exp(entry.score - best))).ToList();
        var total = weights.Sum(entry => entry.weight);

        var occupancy = new Dictionary<int, double>();
        foreach (var (placement, weight) in weights)
        {
            var occupant = placement.FirstOrDefault(slot => slot.Value == lane);
            if (occupant.Value is null)
            {
                continue;
            }

            occupancy[occupant.Key] = occupancy.GetValueOrDefault(occupant.Key) + (weight / total);
        }

        return occupancy;
    }

    /// <summary>
    /// Every way to put the champions in distinct lanes, honouring the pins.
    /// </summary>
    private static List<Dictionary<int, string>> EnumeratePlacements(
        IReadOnlyList<int> champions,
        IReadOnlyList<string> lanes,
        IReadOnlyDictionary<int, string> pinned)
    {
        var results = new List<Dictionary<int, string>>();
        var current = new Dictionary<int, string>();
        var taken = new HashSet<string>(StringComparer.Ordinal);

        // A pin onto a lane another pin already claimed makes the whole set
        // unsatisfiable; the caller handles the empty result.
        foreach (var (championId, lane) in pinned)
        {
            if (!champions.Contains(championId) || !taken.Add(lane))
            {
                return results;
            }
            current[championId] = lane;
        }

        var free = champions.Where(id => !pinned.ContainsKey(id)).ToList();
        Recurse(0);
        return results;

        void Recurse(int index)
        {
            if (index == free.Count)
            {
                results.Add(new Dictionary<int, string>(current));
                return;
            }

            foreach (var lane in lanes)
            {
                if (!taken.Add(lane))
                {
                    continue;
                }
                current[free[index]] = lane;
                Recurse(index + 1);
                current.Remove(free[index]);
                taken.Remove(lane);
            }
        }
    }

    /// <summary>
    /// Log-likelihood of a placement: one implausible slot drags the whole placement down rather than
    /// being averaged away.
    /// </summary>
    private static double Score(
        IReadOnlyDictionary<int, string> placement,
        IReadOnlyDictionary<int, LanePrior> priors)
        => placement.Sum(slot => Math.Log(Probability(slot.Key, slot.Value, priors)));

    private static double Probability(
        int championId,
        string lane,
        IReadOnlyDictionary<int, LanePrior> priors)
    {
        // Never seen, or seen only outside the prior's window (games counted, map empty): a constant, so
        // the others decide. Falling through would floor every lane and punish a stale champion far
        // harder than an unknown one.
        if (!priors.TryGetValue(championId, out var prior) || prior.Games == 0 || prior.ByLane.Count == 0)
        {
            return 1d / LanePositions.All.Count;
        }

        return prior.ByLane.TryGetValue(lane, out var probability)
            ? Math.Max(probability, MinimumLaneProbability)
            : MinimumLaneProbability;
    }

    private static int AgreementWithPrevious(
        IReadOnlyDictionary<int, string> placement,
        IReadOnlyDictionary<int, string>? previous)
        => previous is null
            ? 0
            : placement.Count(slot =>
                previous.TryGetValue(slot.Key, out var lane) && lane == slot.Value);

    /// <summary>
    /// How much worse the best draft reads if this champion leaves this lane, squashed onto 0..1.
    /// </summary>
    /// <remarks>
    /// A logistic on the log-likelihood margin: an even split lands at 0.5. Not the champion's own
    /// play rate: a near one-lane champion is still uncertain when another in the draft wants that
    /// lane more.
    /// </remarks>
    private static double ConfidenceFor(
        int championId,
        string assignedLane,
        double bestScore,
        IReadOnlyList<(Dictionary<int, string> placement, double score)> scored)
    {
        var bestElsewhere = scored
            .Where(entry => entry.placement[championId] != assignedLane)
            .Select(entry => entry.score)
            .DefaultIfEmpty(double.NegativeInfinity)
            .Max();

        if (double.IsNegativeInfinity(bestElsewhere))
        {
            // Only one lane was available to it: certain by construction.
            return 1d;
        }

        var margin = bestScore - bestElsewhere;
        return 1d / (1d + Math.Exp(-margin));
    }
}
