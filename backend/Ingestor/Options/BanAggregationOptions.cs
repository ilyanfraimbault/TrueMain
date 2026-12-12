namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionBanAggregationProcess</c> (#920), the incremental
/// fold behind <c>champion_ban_stats</c>. The working set per match is smaller than the
/// synergy fold's (ten ban rows and the participants' elo bands, no per-participant
/// fan-out), so the same batch size is comfortable. Unlike the synergy fold there is no
/// historical backlog to drain — the flag ships true for every existing match, since bans
/// could not be backfilled — so the per-run cap only ever bounds the matches ingested since
/// the previous run.
/// </summary>
public class BanAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "BanAggregation";

    static string IIngestorOptions.Section => SectionName;
}
