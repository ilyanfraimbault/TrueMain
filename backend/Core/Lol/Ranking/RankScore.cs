namespace Core.Lol.Ranking;

/// <summary>
/// Maps a Riot ranked tuple <c>(tier, division, leaguePoints)</c> to one integer score that sorts the
/// truemains leaderboard.
/// <para>
/// Iron to Diamond have a bounded 0–99 LP range and four divisions, so a division is worth
/// <c>100</c> and a tier <c>400</c>: adjacent tiers never overlap, whatever the LP.
/// </para>
/// <para>
/// Master, Grandmaster and Challenger share one super-tier (weight 7): their LP is unbounded and
/// ladders break ties on raw LP, not the apex tier name, so a high-LP Master outranks a low-LP
/// Challenger, as public ladders show.
/// </para>
/// <para>
/// The web front recomputes this scale in <c>web/app/utils/tiers.ts</c> (<c>rankScore</c>) for the
/// profile LP curve, since the rank-history read-model ships the raw tuple. Change both together;
/// its boundary test freezes the shared anchors.
/// </para>
/// </summary>
public static class RankScore
{
    private const int TierMultiplier = 400;
    private const int DivisionMultiplier = 100;

    /// <summary>
    /// The score for the given ranked tuple, or <c>null</c> when the tier is missing or unknown (sorted
    /// last by <c>NULLS LAST</c>).
    /// </summary>
    public static int? Compute(string? tier, string? division, int leaguePoints)
    {
        if (string.IsNullOrWhiteSpace(tier))
        {
            return null;
        }

        var tierWeight = TierWeight(tier);
        if (tierWeight is null)
        {
            return null;
        }

        var divisionWeight = IsApex(tier) ? 0 : DivisionWeight(division);
        return tierWeight.Value * TierMultiplier + divisionWeight * DivisionMultiplier + leaguePoints;
    }

    private static int? TierWeight(string tier) => tier.Trim().ToUpperInvariant() switch
    {
        "IRON" => 0,
        "BRONZE" => 1,
        "SILVER" => 2,
        "GOLD" => 3,
        "PLATINUM" => 4,
        "EMERALD" => 5,
        "DIAMOND" => 6,
        "MASTER" or "GRANDMASTER" or "CHALLENGER" => 7,
        _ => null,
    };

    private static int DivisionWeight(string? division) => division?.Trim().ToUpperInvariant() switch
    {
        "I" => 3,
        "II" => 2,
        "III" => 1,
        "IV" => 0,
        _ => 0,
    };

    private static bool IsApex(string tier) => tier.Trim().ToUpperInvariant()
        is "MASTER" or "GRANDMASTER" or "CHALLENGER";
}
