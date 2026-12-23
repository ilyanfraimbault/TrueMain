namespace Core.Lol.Ranking;

/// <summary>
/// Per-tier elo buckets that scope champion stats by rank. A game is bucketed by the player's
/// tier at game time (the nearest <c>rank_snapshots</c> capture); no usable snapshot means
/// <see cref="Unranked"/>. One scope row is stored per <see cref="Ladder"/> tier plus
/// <see cref="Unranked"/>.
/// </summary>
/// <remarks>
/// A read-time filter is <see cref="All"/> (never stored), a bare tier (<c>GOLD</c>, that tier
/// only), or a tier plus <see cref="PlusSuffix"/> (<c>GOLD_PLUS</c>, that tier and above).
/// <see cref="TryResolveFilter"/> turns a filter into the stored buckets, so "and above" is one
/// <c>IN</c> query.
/// </remarks>
public static class EloBracket
{
    public const string All = "ALL";
    public const string Iron = "IRON";
    public const string Bronze = "BRONZE";
    public const string Silver = "SILVER";
    public const string Gold = "GOLD";
    public const string Platinum = "PLATINUM";
    public const string Emerald = "EMERALD";
    public const string Diamond = "DIAMOND";
    public const string Master = "MASTER";
    public const string Grandmaster = "GRANDMASTER";
    public const string Challenger = "CHALLENGER";
    public const string Unranked = "UNRANKED";

    /// <summary>Suffix marking an "and above" filter, e.g. <c>GOLD_PLUS</c>.</summary>
    public const string PlusSuffix = "_PLUS";

    /// <summary>
    /// Cache-key token shared by every value that is not a bracket — see
    /// <see cref="ResolveToken"/> for why they get one of their own.
    /// </summary>
    public const string InvalidToken = "invalid";

    /// <summary>
    /// The ranked tiers in ascending order. Position defines "and above": a
    /// <c>TIER_PLUS</c> filter reads this tier and everything after it.
    /// </summary>
    public static readonly IReadOnlyList<string> Ladder =
    [
        Iron,
        Bronze,
        Silver,
        Gold,
        Platinum,
        Emerald,
        Diamond,
        Master,
        Grandmaster,
        Challenger
    ];

    /// <summary>
    /// Buckets stored on scope rows: the <see cref="Ladder"/> tiers plus
    /// <see cref="Unranked"/>. The synthetic <see cref="All"/> filter is the
    /// read-time union of these and is never persisted.
    /// </summary>
    public static readonly IReadOnlyList<string> Persisted = [.. Ladder, Unranked];

    /// <summary>
    /// Maps a Riot ranked tier name (e.g. <c>"DIAMOND"</c>) to its stored
    /// bucket — one bucket per ranked tier, the apex tiers included; unknown /
    /// null / empty tiers map to <see cref="Unranked"/>.
    /// </summary>
    public static string FromTier(string? tier) => tier?.Trim().ToUpperInvariant() switch
    {
        "IRON" => Iron,
        "BRONZE" => Bronze,
        "SILVER" => Silver,
        "GOLD" => Gold,
        "PLATINUM" => Platinum,
        "EMERALD" => Emerald,
        "DIAMOND" => Diamond,
        "MASTER" => Master,
        "GRANDMASTER" => Grandmaster,
        "CHALLENGER" => Challenger,
        _ => Unranked
    };

    /// <summary>
    /// Canonicalises a caller-supplied filter to <see cref="All"/>, a bare tier,
    /// or a <c>TIER_PLUS</c> form; returns <see langword="null"/> when the value
    /// is blank / unrecognised (treated as "no filter" → <see cref="All"/>).
    /// </summary>
    public static string? Normalize(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }

        var value = filter.Trim().ToUpperInvariant();
        if (value == All)
        {
            return All;
        }

        var (tier, andAbove) = SplitFilter(value);
        if (IndexInLadder(tier) < 0)
        {
            return null;
        }

        return andAbove ? tier + PlusSuffix : tier;
    }

    /// <summary>
    /// Resolves a filter to the stored buckets it covers. <see langword="true"/> with
    /// <paramref name="bands"/> null is "every bucket" (blank or <see cref="All"/>);
    /// <see langword="false"/> is "not a bracket at all".
    /// </summary>
    /// <remarks>
    /// The two must not read alike: answering <c>?elo=GOLDD</c> with no restriction would serve
    /// every bracket's games under a Gold label, a fabricated number. The caller decides whether to
    /// reject the request or return its empty state.
    /// </remarks>
    public static bool TryResolveFilter(string? filter, out IReadOnlyList<string>? bands)
    {
        bands = null;

        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        var value = filter.Trim().ToUpperInvariant();
        if (value == All)
        {
            return true;
        }

        var (tier, andAbove) = SplitFilter(value);
        var index = IndexInLadder(tier);
        if (index < 0)
        {
            return false;
        }

        bands = andAbove ? Ladder.Skip(index).ToList() : [Ladder[index]];
        return true;
    }

    /// <summary>
    /// The buckets a filter covers, an unrecognised value degrading to the empty set rather than to
    /// every bucket. <see langword="null"/>, "no restriction", is earned only by blank or
    /// <see cref="All"/>.
    /// </summary>
    /// <remarks>
    /// The safety net under the HTTP boundary, which rejects the same values with a 400: query
    /// services are reachable without MVC and must never widen a scope.
    /// </remarks>
    public static IReadOnlyList<string>? ResolveFilterOrEmpty(string? filter)
        => TryResolveFilter(filter, out var bands) ? bands : [];

    /// <summary>
    /// Cache-key token for a filter: the <see cref="Normalize"/> form, <c>"all"</c> for every bucket,
    /// or <see cref="InvalidToken"/> for a value that is not a bracket.
    /// </summary>
    /// <remarks>
    /// Rejected values answer empty where <c>"all"</c> answers the whole population, so they cannot
    /// share its entry; and they share one token rather than the raw value, so garbage filters cannot
    /// mint unbounded cache entries.
    /// </remarks>
    public static string ResolveToken(string? filter)
    {
        if (!TryResolveFilter(filter, out var bands))
        {
            return InvalidToken;
        }

        return bands is null ? "all" : Normalize(filter)!;
    }

    private static (string Tier, bool AndAbove) SplitFilter(string value)
        => value.EndsWith(PlusSuffix, StringComparison.Ordinal)
            ? (value[..^PlusSuffix.Length], true)
            : (value, false);

    private static int IndexInLadder(string tier)
    {
        for (var i = 0; i < Ladder.Count; i++)
        {
            if (string.Equals(Ladder[i], tier, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
