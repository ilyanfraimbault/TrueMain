namespace Data.ItemContext;

/// <summary>
/// Where each axis's Low / Mid / High bands sit. Bound from configuration, so a band can be moved
/// without a deploy of anything but the ingestor's settings.
/// </summary>
/// <remarks>
/// <para>
/// Bands not calibrated against the measured profile distribution come from the shape of each metric. A
/// mis-centred band cannot invent a situation: it makes an axis less discriminating (a smaller lift, so
/// fewer verdicts survive the floors), never more.
/// </para>
/// <para>
/// Two shapes only. <b>Shares and magnitudes</b> get a low edge and a high edge. <b>Counts</b> (how many
/// enemies are melee, how many allies build like a frontline) get a "Low at most" and a "High at least",
/// because the honest unit there is a number of champions, not a fraction.
/// </para>
/// </remarks>
public sealed class DraftAxisThresholds
{
    /// <summary>Enemy team magic-damage share: below this the team is not a magic-damage team.</summary>
    public double EnemyMagicShareLow { get; set; } = 0.30;

    /// <summary>Enemy team magic-damage share at or above which the team is magic-heavy.</summary>
    public double EnemyMagicShareHigh { get; set; } = 0.55;

    public double EnemyPhysicalShareLow { get; set; } = 0.35;

    public double EnemyPhysicalShareHigh { get; set; } = 0.65;

    /// <summary>Same bands applied to the lane opponent alone.</summary>
    public double OpponentMagicShareLow { get; set; } = 0.30;

    public double OpponentMagicShareHigh { get; set; } = 0.60;

    public double AllyMagicShareLow { get; set; } = 0.30;

    public double AllyMagicShareHigh { get; set; } = 0.55;

    /// <summary>
    /// Healing plus shielding per minute at or above which a champion counts as a sustain
    /// champion, for the enemy-team count and for the lane-opponent flag alike.
    /// </summary>
    /// <remarks>
    /// The upper quartile of the measured profile distribution. An edge below the median makes most enemies
    /// "sustain champions" and leaves the axis unable to separate anything.
    /// </remarks>
    public double SustainChampionPerMinute { get; set; } = 450d;

    /// <summary>Seconds of crowd control per minute at or above which a champion counts as a CC champion.</summary>
    /// <remarks>
    /// The upper quartile of the measured distribution. An edge above p90 lets barely any champion qualify,
    /// so every game falls in the Low bucket and no item (tenacity included) can be explained by enemy crowd
    /// control.
    /// </remarks>
    public double CrowdControlChampionPerMinute { get; set; } = 1.2d;

    /// <summary>Share of games completing a purely defensive item at or above which a champion counts as frontline.</summary>
    public double FrontlineChampionRate { get; set; } = 0.50;

    /// <summary>Share of games completing a crit item at or above which a champion counts as a crit carrier.</summary>
    public double CritChampionRate { get; set; } = 0.50;

    /// <summary>Share of games completing an armour-penetration item at or above which a champion counts as one.</summary>
    public double ArmorPenetrationChampionRate { get; set; } = 0.50;

    /// <summary>At most this many enemies of a kind is a Low count; at least <see cref="EnemyCountHigh"/> is High.</summary>
    public int EnemyCountLow { get; set; }

    public int EnemyCountHigh { get; set; } = 2;

    /// <summary>Melee enemies are common, so this axis gets its own, higher band.</summary>
    public int EnemyMeleeCountLow { get; set; } = 1;

    public int EnemyMeleeCountHigh { get; set; } = 4;

    public int AllyFrontlineCountLow { get; set; }

    public int AllyFrontlineCountHigh { get; set; } = 2;

    /// <summary>
    /// The lane opponent's own mean gold lead at 10 minutes, in gold: below the low edge it
    /// is a champion that usually loses lane, at or above the high edge it is a bully.
    /// </summary>
    public double OpponentLanePressureLow { get; set; } = -100d;

    public double OpponentLanePressureHigh { get; set; } = 150d;

    /// <summary>
    /// The champion's own gold lead at 15 minutes, in gold: the strictest bands, since the lead is worth a
    /// sentence only when it changes what the player should buy.
    /// </summary>
    /// <remarks>
    /// Set at the deciles of the measured distribution, so <c>High</c> means the lane is genuinely won. An
    /// edge at the lane-verdict threshold calls a large share of games "ahead" and turns the axis into a
    /// proxy for "the game lasted long enough to buy things".
    /// </remarks>
    public double OwnGoldLeadLow { get; set; } = -1800d;

    public double OwnGoldLeadHigh { get; set; } = 1800d;
}
