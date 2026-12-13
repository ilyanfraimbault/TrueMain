namespace Data.Aggregation;

/// <summary>
/// What a <c>(champion, lane)</c> <b>line</b> is on a patch: the unit the public directory renders, the
/// admin's patch-coverage page counts, and the serving decision rests on.
///
/// <para>
/// Three consumers have to agree on it. <c>ChampionSummariesQueryService</c> renders the lines that
/// clear the floor, <c>PatchCoverageQueryService</c> reports how many clear it, and
/// <c>ChampionAggregateScopeResolver</c> decides whether a patch has enough of them to be served. If the
/// count that gates serving drifted from the count that renders, the site would switch onto a patch its
/// own directory then declares empty.
/// </para>
///
/// <para>
/// Neither rule is guessable from the schema. A <c>champion_aggregate_scopes</c> row is per (account,
/// champion, patch, platform, queue, lane, elo), so one line is the sum of many rows. And a blank
/// <c>Position</c> is the "no lane" sentinel (the column is non-nullable): the directory drops it, so it
/// is not coverage either.
/// </para>
/// </summary>
public static class ChampionDirectoryLines
{
    /// <summary>
    /// Whether a scope row carries a lane at all. Trimmed rather than compared against <c>""</c>: the
    /// no-lane sentinel has been written both empty and blank.
    /// </summary>
    public static bool CarriesLane(string position) => position.Trim().Length > 0;

    /// <summary>
    /// Whether a line's sample is large enough for the directory to rank it —
    /// <c>ChampionsList:MinSampleGames</c>. A floor of 0 or less keeps every line.
    /// </summary>
    public static bool ClearsFloor(ChampionDirectoryLine line, int floor) => line.Games >= floor;

    /// <summary>
    /// The below-floor lines worth naming, <b>closest to the floor first</b>: the ones on
    /// their champion's <b>primary lane</b> among <paramref name="lines"/> — the lane holding
    /// the most of its games there.
    /// <para>
    /// The primary lane is read off the lines themselves rather than from a champion's global
    /// identity, because the question is patch-relative — "is this line the champion's role
    /// <em>here</em>" — and a patch a champion is being flexed on is exactly what a hard-coded
    /// role gets wrong. A champion holding one lane has it as its primary by construction, and
    /// ties break on the lane name so the answer is deterministic.
    /// </para>
    /// <para>
    /// Everything else is the off-role tail: short of games because nobody plays the champion there, not
    /// because the patch is short of matches. Listing it would bury the lines that explain a thin patch
    /// under one-game picks. It is left out of this list, never out of the count of lines below the floor.
    /// </para>
    /// </summary>
    public static IReadOnlyList<ChampionDirectoryLine> BelowFloorOnPrimaryLane(
        IReadOnlyCollection<ChampionDirectoryLine> lines,
        int floor)
    {
        var primaryLanes = lines
            .GroupBy(line => line.ChampionId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderByDescending(line => line.Games)
                    .ThenBy(line => line.Position, StringComparer.Ordinal)
                    .First()
                    .Position);

        return [.. lines
            .Where(line => !ClearsFloor(line, floor) && primaryLanes[line.ChampionId] == line.Position)
            // Closest to the floor first: a thin patch's real question is "how far off is it",
            // and the lines about to clear answer it.
            .OrderByDescending(line => line.Games)
            .ThenBy(line => line.ChampionId)
            .ThenBy(line => line.Position, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Folds per-scope game sums into one line per <c>(patch, champion, lane)</c>,
    /// dropping the lane-less rows. Callers hand over rows already grouped in SQL;
    /// this collapses whatever grouping remains — including two <c>GameVersion</c>
    /// forms that normalise onto the same patch, which are one patch and not two.
    /// </summary>
    public static IReadOnlyList<ChampionDirectoryLine> Fold(IEnumerable<ChampionDirectoryLine> rows)
        => [.. rows
            .Where(row => CarriesLane(row.Position))
            .GroupBy(row => (row.Patch, row.ChampionId, row.Position))
            .Select(group => new ChampionDirectoryLine(
                group.Key.Patch,
                group.Key.ChampionId,
                group.Key.Position,
                group.Sum(row => row.Games)))];
}

/// <summary>
/// One <c>(champion, lane)</c> line on a patch and the games behind it. Also used as
/// the input shape of <see cref="ChampionDirectoryLines.Fold"/>, where
/// <see cref="Games"/> is a partial sum rather than the line's total.
/// </summary>
public readonly record struct ChampionDirectoryLine(string Patch, int ChampionId, string Position, long Games);
