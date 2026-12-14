namespace TrueMain.ReadModels.Ops;

/// <summary>
/// One time bucket of the matches-over-time histogram, chronological, counted by game date
/// (<c>Match.GameStartTimeUtc</c>), not ingestion date, which clusters on the days the ingestor ran.
/// <para><see cref="Bucket"/> is the ISO-8601 truncated period start for week/month/year, and
/// the normalised "MAJOR.MINOR" patch for the patch granularity.</para>
/// </summary>
public sealed record MatchTimeBucket
{
    public string Bucket { get; init; } = string.Empty;

    public long Matches { get; init; }
}
