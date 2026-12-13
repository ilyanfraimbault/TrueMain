namespace Core.Lol.Performance;

/// <summary>
/// The per-player match performance score, an integer 0–100 graded from stored data. A pure
/// function of its <see cref="PerformanceScoreInput"/>, so any read path can recompute it without
/// a schema change.
/// </summary>
/// <remarks>
/// <para>
/// Eight components are normalized to 0..1 and folded into a weighted average rescaled to
/// 0..100. A component whose input is missing is dropped and its weight redistributed, never
/// scored as zero, which would punish a player for a gap in our data.
/// </para>
/// <list type="bullet">
///   <item><description><b>Combat</b>: KDA, linear up to <see cref="KdaFullMarks"/>; capped so
///   one blowout stat cannot swamp the rest.</description></item>
///   <item><description><b>Kill participation</b>: clamped to 1, since shared assists can push
///   the raw ratio past it.</description></item>
///   <item><description><b>Damage share</b> and <b>gold share</b>: linear bands; gold's is
///   tighter because passive income compresses it, and weighs less because the two
///   correlate.</description></item>
///   <item><description><b>Farming</b> and <b>vision</b>: per minute, against a role-specific
///   reference, so a support is not graded on a mid laner's wave count.</description></item>
///   <item><description><b>Laning</b> and <b>mid game</b>: leads over the lane opponent at the
///   timeline marks up to <see cref="LaningPhaseLastMinute"/>, and after it (a game that ends
///   before the first later mark drops the mid game).</description></item>
/// </list>
/// <para>
/// Each position has its own weights (<see cref="RoleProfile.For"/>). Excluded on purpose:
/// objective participation, damage taken, heal/shield and ward counts are not ingested, and
/// inventing them would fabricate numbers; no win bonus either, since winners already score
/// higher through KDA, farm and leads.
/// </para>
/// </remarks>
public static class PerformanceScore
{
    /// <summary>
    /// Last timeline mark of the laning phase: marks at or below it feed the laning component, later
    /// ones the mid game.
    /// </summary>
    public const int LaningPhaseLastMinute = 15;

    /// <summary>Gold lead <em>per elapsed minute</em> at which a mark's gold term saturates.</summary>
    public const double GoldSpanPerMinute = 100d;

    /// <summary>CS lead per elapsed minute at which a mark's cs term saturates.</summary>
    public const double CsSpanPerMinute = 2d;

    /// <summary>XP lead per elapsed minute at which a mark's xp term saturates.</summary>
    public const double XpSpanPerMinute = 100d;

    /// <summary>KDA at which the combat component saturates.</summary>
    private const double KdaFullMarks = 6.0d;

    /// <summary>Damage-share band: 5% of the team's damage scores 0, 35% scores 1.</summary>
    private const double DamageShareFloor = 0.05d;
    private const double DamageShareCeiling = 0.35d;

    /// <summary>Gold-share band: 10% of the team's gold scores 0, 30% scores 1.</summary>
    private const double GoldShareFloor = 0.10d;
    private const double GoldShareCeiling = 0.30d;

    /// <summary>Blend of the three leads inside one timeline mark.</summary>
    private const double LeadGoldWeight = 0.50d;
    private const double LeadCsWeight = 0.25d;
    private const double LeadXpWeight = 0.25d;

    /// <summary>
    /// Grades one participant on 0–100. Combat is always available, so at least one component always
    /// contributes.
    /// </summary>
    public static int Compute(PerformanceScoreInput input) => Explain(input).Score;

    /// <summary>
    /// The same grading as <see cref="Compute"/>, keeping each component's nominal weight, its 0..1
    /// grade (<c>null</c> when dropped for want of data) and the share of the score it carried after
    /// redistribution.
    /// </summary>
    public static PerformanceScoreBreakdown Explain(PerformanceScoreInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var profile = RoleProfile.For(input.TeamPosition);
        var minutes = input.GameDurationMinutes;

        // A null value means the input is missing, so the component drops out. Order matches
        // PerformanceComponentKind so callers may index the result positionally.
        var graded = new (PerformanceComponentKind Kind, double Weight, double? Value)[]
        {
            (PerformanceComponentKind.Combat, profile.Combat, Combat(input)),
            (PerformanceComponentKind.KillParticipation, profile.KillParticipation, KillParticipation(input)),
            (PerformanceComponentKind.DamageShare, profile.DamageShare, Share(
                input.DamageToChampions, input.TeamDamageToChampions, DamageShareFloor, DamageShareCeiling)),
            (PerformanceComponentKind.GoldShare, profile.GoldShare, Share(
                input.GoldEarned, input.TeamGoldEarned, GoldShareFloor, GoldShareCeiling)),
            (PerformanceComponentKind.Farming, profile.Farming, PerMinute(input.Cs, minutes, profile.CsPerMinuteFullMarks)),
            (PerformanceComponentKind.Vision, profile.Vision, PerMinute(input.VisionScore, minutes, profile.VisionPerMinuteFullMarks)),
            (PerformanceComponentKind.Laning, profile.Laning, Leads(input, laningPhase: true)),
            (PerformanceComponentKind.MidGame, profile.MidGame, Leads(input, laningPhase: false)),
        };

        var totalWeight = 0d;
        var weighted = 0d;
        foreach (var (_, weight, value) in graded)
        {
            if (value is null || weight <= 0d)
            {
                continue;
            }

            totalWeight += weight;
            weighted += weight * value.Value;
        }

        var components = new PerformanceComponentScore[graded.Length];
        for (var i = 0; i < graded.Length; i++)
        {
            var (kind, weight, value) = graded[i];
            var counts = value is not null && weight > 0d && totalWeight > 0d;
            components[i] = new PerformanceComponentScore
            {
                Kind = kind,
                Weight = weight,
                Value = value,
                EffectiveWeight = counts ? weight / totalWeight : 0d,
            };
        }

        // Unreachable while every profile weights Combat, which is never null; guards the division so a
        // profile that zeroes it degrades to 0 instead of casting a NaN.
        var score = totalWeight <= 0d
            ? 0
            // AwayFromZero rather than banker's rounding, so a reader reproduces the score by hand.
            : (int)Math.Round(100d * weighted / totalWeight, MidpointRounding.AwayFromZero);

        return new PerformanceScoreBreakdown
        {
            Score = score,
            Components = components,
        };
    }

    private static double Combat(PerformanceScoreInput input)
    {
        var kda = (input.Kills + input.Assists) / (double)Math.Max(1, input.Deaths);
        return Clamp01(kda / KdaFullMarks);
    }

    private static double? KillParticipation(PerformanceScoreInput input)
        => input.TeamKills <= 0
            ? null
            : Clamp01((input.Kills + input.Assists) / (double)input.TeamKills);

    private static double? Share(int value, int teamTotal, double floor, double ceiling)
        => teamTotal <= 0 ? null : Band(value / (double)teamTotal, floor, ceiling);

    private static double? PerMinute(int total, double minutes, double fullMarks)
        => minutes <= 0d || fullMarks <= 0d ? null : Clamp01(total / minutes / fullMarks);

    /// <summary>
    /// Folds one phase's lane leads into a 0..1 grade. Each mark saturates at a span proportional to
    /// its minute (a gold lead dominant early is ordinary late), then the marks are averaged weighted
    /// by that minute, so later marks carry more. Null when the phase has no usable mark; marks at a
    /// non-positive minute are ignored.
    /// </summary>
    private static double? Leads(PerformanceScoreInput input, bool laningPhase)
    {
        var totalWeight = 0d;
        var weighted = 0d;

        foreach (var lead in input.LaneLeads)
        {
            if (lead.Minute <= 0 || (lead.Minute <= LaningPhaseLastMinute) != laningPhase)
            {
                continue;
            }

            var value = (LeadGoldWeight * Centered(lead.GoldDiff, GoldSpanPerMinute * lead.Minute))
                        + (LeadCsWeight * Centered(lead.CsDiff, CsSpanPerMinute * lead.Minute))
                        + (LeadXpWeight * Centered(lead.XpDiff, XpSpanPerMinute * lead.Minute));

            totalWeight += lead.Minute;
            weighted += lead.Minute * value;
        }

        return totalWeight <= 0d ? null : weighted / totalWeight;
    }

    /// <summary>Maps a signed lead to 0..1 with a dead-even lane sitting at 0.5.</summary>
    private static double Centered(int diff, double span)
        => Clamp01(0.5d + (diff / (2d * span)));

    /// <summary>Linear map of <paramref name="value"/> from <paramref name="floor"/>=0 to <paramref name="ceiling"/>=1.</summary>
    private static double Band(double value, double floor, double ceiling)
        => Clamp01((value - floor) / (ceiling - floor));

    private static double Clamp01(double value) => Math.Clamp(value, 0d, 1d);

    /// <summary>
    /// Per-role weights, summing to 100, plus the per-minute references that grade each role against
    /// its own realistic ceiling.
    /// </summary>
    private readonly record struct RoleProfile(
        double Combat,
        double KillParticipation,
        double DamageShare,
        double GoldShare,
        double Farming,
        double Vision,
        double Laning,
        double MidGame,
        double CsPerMinuteFullMarks,
        double VisionPerMinuteFullMarks)
    {
        /// <summary>
        /// Weight profile for a Riot team position, case-insensitive. An empty or unknown position gets
        /// a neutral profile, roughly the average of the five lanes, so nothing is graded on a role
        /// assumption we cannot back.
        /// </summary>
        public static RoleProfile For(string? teamPosition) => teamPosition?.Trim().ToUpperInvariant() switch
        {
            // Combat, KP, Damage, Gold, Farm, Vision, Laning, MidGame | cs/min ref, vision/min ref
            "TOP" => new(20, 19, 16, 7, 14, 5, 12, 7, 9.0d, 0.9d),
            "JUNGLE" => new(18, 18, 14, 7, 14, 7, 12, 10, 6.5d, 1.2d),
            "MIDDLE" => new(20, 20, 18, 7, 14, 5, 10, 6, 9.0d, 0.9d),
            "BOTTOM" => new(20, 15, 20, 7, 16, 4, 10, 8, 9.5d, 0.8d),
            "UTILITY" => new(18, 28, 7, 4, 5, 24, 8, 6, 2.0d, 2.4d),
            _ => new(20, 20, 16, 7, 12, 7, 10, 8, 8.0d, 1.0d),
        };
    }
}
