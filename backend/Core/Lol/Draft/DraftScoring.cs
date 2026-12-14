namespace Core.Lol.Draft;

/// <summary>
/// One measured difference behind a draft suggestion: a win-rate delta in
/// probability points (0.031 = +3.1 pts) and the games it rests on.
/// </summary>
public readonly record struct DraftComponent(double Delta, int Games)
{
    public static readonly DraftComponent None = new(0d, 0);

    /// <summary>
    /// The delta pulled towards zero by how little evidence it has: <c>delta × n / (n + k)</c>,
    /// empirical-Bayes shrinkage towards "no effect". It orders the suggestions; the figure shown to
    /// the player stays the measured one.
    /// </summary>
    public double Shrunk(double shrinkGames)
        => Games <= 0 ? 0d : Delta * Games / (Games + Math.Max(0d, shrinkGames));
}

/// <summary>
/// How the draft components weigh against each other. Lane first, the team after is a product
/// decision; the values are the ones the back-test in <c>backend/Tools/DraftEvaluation</c>
/// settles.
/// </summary>
public sealed record DraftScoringWeights
{
    public static readonly DraftScoringWeights Default = new();

    /// <summary>Weight of the lane term (resolved opponent, or the blind expectation).</summary>
    public double Lane { get; init; } = 1d;

    /// <summary>
    /// Weight of the champion's own strength at the lane: its win rate there minus the lane's
    /// average. The matchup and blind terms are deltas against the champion's own rate, so without
    /// this a champion that wins everywhere scores like one that loses everywhere.
    /// </summary>
    public double Strength { get; init; } = 0.5d;

    /// <summary>Weight of the ally synergy term, an average over the allies on the board.</summary>
    public double Synergy { get; init; } = 0.25d;

    /// <summary>
    /// Weight of the enemy-team term: the mean pairing with the enemies beyond our lane. Zero until
    /// the back-test sets it.
    /// </summary>
    public double Enemy { get; init; } = 0d;

    /// <summary>
    /// Weight of the team-composition term: how the candidate's win rate moves when its allies'
    /// damage mix and frontline sit where the board puts them. Zero until the back-test sets it;
    /// until then the reading is stated as a reason and never moves the order.
    /// </summary>
    public double TeamFit { get; init; } = 0d;

    /// <summary>
    /// The <c>k</c> of <see cref="DraftComponent.Shrunk"/>: the games at which a
    /// delta keeps half its value.
    /// </summary>
    public double ShrinkGames { get; init; } = 400d;

    /// <summary>
    /// Weight of an ally who is only hovering a champion, against 1 for a locked
    /// one: a hover is an intention the ally can still change.
    /// </summary>
    public double HoveredAlly { get; init; } = 0.5d;
}

/// <summary>
/// The terms read off the rest of the board, the enemy team beyond our lane and our team's
/// composition, each shrunk.
/// </summary>
public readonly record struct DraftBoardTerms(double EnemyShrunk = 0d, double TeamFitShrunk = 0d);

/// <summary>An ally on the board, as the synergy term sees it.</summary>
public readonly record struct DraftAllyPairing(DraftComponent Pairing, bool Hovered);

/// <summary>
/// An enemy on the board, as the enemy-team term sees it: the candidate's measured
/// pairing against it, and how much it counts — the chance it is <em>not</em> our lane
/// opponent, whose matchup the lane term already carries.
/// </summary>
public readonly record struct DraftEnemyPairing(DraftComponent Pairing, double Weight);

/// <summary>
/// The candidate's expected matchup over the lane opponents still available, before the enemy
/// has shown one.
/// </summary>
/// <param name="Delta">
/// The matchup deltas into the opponents we have games on, weighted by how often each is played
/// on the lane.
/// </param>
/// <param name="Games">Games behind those matchups, summed.</param>
/// <param name="Shrunk">
/// The same expectation over every available opponent, each delta shrunk; an unseen opponent
/// counts as no effect. This is what ranks.
/// </param>
/// <param name="LosingInto">
/// Of the <paramref name="LikelyOpponents"/>, how many the candidate is clearly behind into.
/// </param>
/// <param name="LikelyOpponents">The most-played available opponents the lower tail is counted over.</param>
public readonly record struct BlindSafety(
    double Delta,
    int Games,
    double Shrunk,
    int LosingInto,
    int LikelyOpponents)
{
    public static readonly BlindSafety None = new(0d, 0, 0d, 0, 0);

    public DraftComponent Component => new(Delta, Games);
}

/// <summary>
/// The arithmetic of the draft suggestions, free of data access so the API and the offline
/// back-test score with the same code.
/// </summary>
/// <remarks>
/// Every input is a measured win-rate difference with its games. The total is a ranking key
/// only, never shown and never named as a chance to win.
/// </remarks>
public static class DraftScoring
{
    /// <summary>How many of the lane's most-played opponents the lower tail is counted over.</summary>
    public const int LikelyOpponentCount = 8;

    /// <summary>
    /// A matchup is "clearly behind" at −2 pts or worse once shrunk: a raw −2
    /// over a handful of games does not qualify, a −2 over thousands does.
    /// </summary>
    public const double ClearlyLosingDelta = -0.02d;

    /// <summary>
    /// The candidate's blind-pick safety over <paramref name="opponentShares"/>, the opponents still
    /// available with their weight on the lane (any non-negative scale, normalised here).
    /// </summary>
    /// <param name="versus">The candidate's matchup delta into each opponent it has games on.</param>
    /// <param name="opponentShares">The available opponents and how much each is played on the lane.</param>
    /// <param name="shrinkGames">The shrinkage <c>k</c>.</param>
    public static BlindSafety Blind(
        IReadOnlyDictionary<int, DraftComponent> versus,
        IReadOnlyDictionary<int, double> opponentShares,
        double shrinkGames)
    {
        var total = opponentShares.Values.Where(share => share > 0d).Sum();
        if (total <= 0d)
        {
            return BlindSafety.None;
        }

        double measuredWeight = 0d, measured = 0d, shrunk = 0d;
        var games = 0;
        foreach (var (opponent, rawShare) in opponentShares)
        {
            if (rawShare <= 0d || !versus.TryGetValue(opponent, out var pairing) || pairing.Games <= 0)
            {
                continue;
            }

            var share = rawShare / total;
            measuredWeight += share;
            measured += share * pairing.Delta;
            shrunk += share * pairing.Shrunk(shrinkGames);
            games += pairing.Games;
        }

        var likely = opponentShares
            .Where(entry => entry.Value > 0d)
            .OrderByDescending(entry => entry.Value)
            .ThenBy(entry => entry.Key)
            .Take(LikelyOpponentCount)
            .Select(entry => entry.Key)
            .ToList();
        var losingInto = likely.Count(opponent =>
            versus.TryGetValue(opponent, out var pairing)
            && pairing.Shrunk(shrinkGames) <= ClearlyLosingDelta);

        return new BlindSafety(
            measuredWeight > 0d ? measured / measuredWeight : 0d,
            games,
            shrunk,
            losingInto,
            likely.Count);
    }

    /// <summary>
    /// The candidate's matchup against an enemy whose lane is still a guess:
    /// each enemy's delta weighted by the chance the solver gives it of being in
    /// our lane, conditional on our lane being taken at all.
    /// </summary>
    /// <param name="versus">The candidate's matchup delta into each opponent it has games on.</param>
    /// <param name="occupancy">Per enemy, the probability it plays our lane.</param>
    /// <param name="shrinkGames">The shrinkage <c>k</c>.</param>
    /// <returns>
    /// The measured weighted delta and games, the shrunk weighted delta, and the
    /// total probability our lane opponent is already on the board.
    /// </returns>
    public static (DraftComponent Measured, double Shrunk, double Occupied) Lane(
        IReadOnlyDictionary<int, DraftComponent> versus,
        IReadOnlyDictionary<int, double> occupancy,
        double shrinkGames)
    {
        var occupied = Math.Clamp(occupancy.Values.Where(p => p > 0d).Sum(), 0d, 1d);
        if (occupied <= 0d)
        {
            return (DraftComponent.None, 0d, 0d);
        }

        double weight = 0d, measured = 0d, shrunk = 0d, games = 0d;
        foreach (var (enemy, probability) in occupancy)
        {
            if (probability <= 0d)
            {
                continue;
            }

            var pairing = versus.GetValueOrDefault(enemy, DraftComponent.None);
            shrunk += probability * pairing.Shrunk(shrinkGames);
            if (pairing.Games > 0)
            {
                weight += probability;
                measured += probability * pairing.Delta;
                games += probability * pairing.Games;
            }
        }

        var sum = occupancy.Values.Where(p => p > 0d).Sum();
        return (
            weight > 0d ? new DraftComponent(measured / weight, (int)Math.Round(games / weight)) : DraftComponent.None,
            shrunk / sum,
            occupied);
    }

    /// <summary>
    /// The mean shrunk pairing over every ally on the board, an unmeasured pairing counting as no
    /// effect, so four allies weigh what one does. Hovered allies count
    /// <see cref="DraftScoringWeights.HoveredAlly"/>.
    /// </summary>
    public static (DraftComponent Measured, double Shrunk) Synergy(
        IReadOnlyList<DraftAllyPairing> allies,
        DraftScoringWeights weights)
    {
        double total = 0d, shrunk = 0d, measuredWeight = 0d, measured = 0d;
        var games = 0;
        foreach (var ally in allies)
        {
            var weight = ally.Hovered ? weights.HoveredAlly : 1d;
            if (weight <= 0d)
            {
                continue;
            }

            total += weight;
            shrunk += weight * ally.Pairing.Shrunk(weights.ShrinkGames);
            if (ally.Pairing.Games > 0)
            {
                measuredWeight += weight;
                measured += weight * ally.Pairing.Delta;
                games += ally.Pairing.Games;
            }
        }

        return (
            measuredWeight > 0d ? new DraftComponent(measured / measuredWeight, games) : DraftComponent.None,
            total > 0d ? shrunk / total : 0d);
    }

    /// <summary>
    /// The weighted mean shrunk pairing over the enemies on the board, each weighted by the chance
    /// it plays elsewhere than our lane.
    /// </summary>
    public static (DraftComponent Measured, double Shrunk) Enemy(
        IReadOnlyList<DraftEnemyPairing> enemies,
        double shrinkGames)
    {
        double total = 0d, shrunk = 0d, measuredWeight = 0d, measured = 0d;
        var games = 0;
        foreach (var enemy in enemies)
        {
            if (enemy.Weight <= 0d)
            {
                continue;
            }

            total += enemy.Weight;
            shrunk += enemy.Weight * enemy.Pairing.Shrunk(shrinkGames);
            if (enemy.Pairing.Games > 0)
            {
                measuredWeight += enemy.Weight;
                measured += enemy.Weight * enemy.Pairing.Delta;
                games += enemy.Pairing.Games;
            }
        }

        return (
            measuredWeight > 0d ? new DraftComponent(measured / measuredWeight, games) : DraftComponent.None,
            total > 0d ? shrunk / total : 0d);
    }

    /// <summary>
    /// The ranking key: the lane term (the resolved opponent where the board shows one, the blind
    /// expectation for the share still unknown), then strength, enemy team, composition and allies.
    /// </summary>
    public static double Score(
        double laneShrunk,
        double laneOccupied,
        double blindShrunk,
        double strengthShrunk,
        double synergyShrunk,
        DraftScoringWeights weights,
        DraftBoardTerms board = default)
    {
        var occupied = Math.Clamp(laneOccupied, 0d, 1d);
        var lane = (occupied * laneShrunk) + ((1d - occupied) * blindShrunk);
        return (weights.Lane * lane)
            + (weights.Strength * strengthShrunk)
            + (weights.Enemy * board.EnemyShrunk)
            + (weights.TeamFit * board.TeamFitShrunk)
            + (weights.Synergy * synergyShrunk);
    }

    /// <summary>
    /// One axis of the team-composition term: the candidate's win rate in the games whose allies sat
    /// in the board's band of that axis, minus its win rate over the whole cohort.
    /// </summary>
    public static DraftComponent Fit(int bandGames, int bandWins, int overallGames, int overallWins)
        => bandGames <= 0 || overallGames <= 0
            ? DraftComponent.None
            : new DraftComponent(((double)bandWins / bandGames) - ((double)overallWins / overallGames), bandGames);

    /// <summary>
    /// The mean over the axes the board can place, each shrunk. The axes describe the same games, so
    /// their games are not summed: the measured figure carries the largest band's.
    /// </summary>
    public static (DraftComponent Measured, double Shrunk) TeamFit(
        IReadOnlyList<DraftComponent> axes,
        double shrinkGames)
    {
        var measured = axes.Where(axis => axis.Games > 0).ToList();
        if (measured.Count == 0)
        {
            return (DraftComponent.None, 0d);
        }

        return (
            new DraftComponent(measured.Average(axis => axis.Delta), measured.Max(axis => axis.Games)),
            axes.Average(axis => axis.Shrunk(shrinkGames)));
    }

    /// <summary>
    /// The champion's strength at the lane: its win rate there minus the lane's
    /// average win rate, over its games at the lane.
    /// </summary>
    public static DraftComponent Strength(int games, int wins, double laneAverageRate)
        => games <= 0 ? DraftComponent.None : new DraftComponent(((double)wins / games) - laneAverageRate, games);

    /// <summary>
    /// How much the enemy champion threatens our pick: how far behind the pick is
    /// into it, shrunk, times how often it is played on our lane. Zero when the
    /// pick is not behind.
    /// </summary>
    public static double Threat(DraftComponent pickVersusEnemy, double enemyLaneShare, double shrinkGames)
        => Math.Max(0d, -pickVersusEnemy.Shrunk(shrinkGames)) * Math.Max(0d, enemyLaneShare);
}
