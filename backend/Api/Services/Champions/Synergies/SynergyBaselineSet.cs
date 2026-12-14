using Core.Lol.Synergy;
using Data.Entities;

namespace TrueMain.Services.Champions.Synergies;

/// <summary>
/// One folded row of <c>champion_synergy_baseline_stats</c>: a champion's games and
/// wins at a lane on one side (<see cref="SynergyBaselineSide.Self"/> or
/// <see cref="SynergyBaselineSide.Ally"/>), summed over the requested scope.
/// </summary>
internal sealed record SynergyBaselineRow(string Side, int ChampionId, string TeamPosition, int Games, int Wins);

/// <summary>A marginal sample — games and wins — read out of a <see cref="SynergyBaselineSet"/>.</summary>
internal readonly record struct SynergyMarginal(int Games, int Wins)
{
    public static SynergyMarginal Empty { get; } = new(0, 0);

    public double WinRate => RateMath.Rate(Wins, Games);
}

/// <summary>
/// The marginals of one scope, indexed for lookup: the inputs of
/// <see cref="SynergyMath.ExpectedWinRate"/>, kept apart from the query so the model runs without a
/// database. The cohort sums the <c>SELF</c> side, one row per tracked participant per match, so it
/// never double-counts a game the way the four-per-participant <c>ALLY</c> side would.
/// </summary>
internal sealed class SynergyBaselineSet
{
    private readonly Dictionary<(int ChampionId, string Position), SynergyMarginal> _self;
    private readonly Dictionary<(int ChampionId, string Position), SynergyMarginal> _ally;

    /// <summary>Ally games per champion summed over every lane — <see cref="IsRealLane"/>'s denominator.</summary>
    private readonly Dictionary<int, int> _laneTotals;

    private SynergyBaselineSet(
        Dictionary<(int, string), SynergyMarginal> self,
        Dictionary<(int, string), SynergyMarginal> ally,
        Dictionary<int, int> laneTotals,
        int cohortGames,
        int cohortWins)
    {
        _self = self;
        _ally = ally;
        _laneTotals = laneTotals;
        CohortGames = cohortGames;
        CohortWins = cohortWins;
    }

    public int CohortGames { get; }

    public int CohortWins { get; }

    public double CohortWinRate => RateMath.Rate(CohortWins, CohortGames);

    public static SynergyBaselineSet From(IReadOnlyList<SynergyBaselineRow> rows)
    {
        var self = new Dictionary<(int, string), SynergyMarginal>();
        var ally = new Dictionary<(int, string), SynergyMarginal>();
        var laneTotals = new Dictionary<int, int>();
        var cohortGames = 0;
        var cohortWins = 0;

        foreach (var row in rows)
        {
            if (string.Equals(row.Side, SynergyBaselineSide.Self, StringComparison.Ordinal))
            {
                self[(row.ChampionId, row.TeamPosition)] = new SynergyMarginal(row.Games, row.Wins);
                cohortGames += row.Games;
                cohortWins += row.Wins;
            }
            else if (string.Equals(row.Side, SynergyBaselineSide.Ally, StringComparison.Ordinal))
            {
                ally[(row.ChampionId, row.TeamPosition)] = new SynergyMarginal(row.Games, row.Wins);
                laneTotals[row.ChampionId] = laneTotals.GetValueOrDefault(row.ChampionId, 0) + row.Games;
            }
        }

        return new SynergyBaselineSet(self, ally, laneTotals, cohortGames, cohortWins);
    }

    /// <summary>The champion's own marginal, or an empty one when it has no games in scope.</summary>
    public SynergyMarginal Self(int championId, string position)
        => _self.GetValueOrDefault((championId, position), SynergyMarginal.Empty);

    /// <summary>The champion's marginal as somebody's teammate, or an empty one.</summary>
    public SynergyMarginal Ally(int championId, string position)
        => _ally.GetValueOrDefault((championId, position), SynergyMarginal.Empty);

    /// <summary>
    /// Expected win rate of the tracked side with teammates of the given rates, anchored on this
    /// scope's cohort rate.
    /// </summary>
    public double ExpectedWinRate(double selfWinRate, ReadOnlySpan<double> allyWinRates)
        => SynergyMath.ExpectedWinRate(selfWinRate, allyWinRates, CohortWinRate);

    /// <summary>
    /// Whether <paramref name="position"/> is a lane this champion plays: its share of the champion's
    /// ally games across every lane, against <paramref name="minLanePlayRate"/>. No ally games at all
    /// fails, since nothing is known about its roles.
    /// </summary>
    /// <remarks>
    /// The denominator is the champion's whole <c>ALLY</c> side, not the pairing rows, which are
    /// filtered to one champion's teammates on other lanes: a share from them would make a jungler
    /// read as a 100% toplaner on another jungler's page.
    /// </remarks>
    public bool IsRealLane(int championId, string position, double minLanePlayRate)
    {
        if (minLanePlayRate <= 0d)
        {
            return true;
        }

        var lane = Ally(championId, position).Games;
        if (lane == 0)
        {
            return false;
        }

        var acrossLanes = _laneTotals.GetValueOrDefault(championId, 0);
        return acrossLanes > 0 && (double)lane / acrossLanes >= minLanePlayRate;
    }
}
