namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// Rank-history payload, wrapping the per-snapshot rows so the shape can grow without breaking
/// the consumer.
/// </summary>
public sealed class RankHistoryReadModel
{
    public IReadOnlyList<RankHistoryEntryReadModel> Entries { get; init; }
        = Array.Empty<RankHistoryEntryReadModel>();
}

/// <summary>
/// One <c>RankSnapshot</c> row. At most one exists per account per UTC day (see
/// <c>RankSnapshotWriter</c>), so the gap between two rows spans however long the player held the
/// earlier rank.
/// </summary>
public sealed class RankHistoryEntryReadModel
{
    public DateTime CapturedAtUtc { get; init; }

    public string Tier { get; init; } = string.Empty;

    public string Division { get; init; } = string.Empty;

    public int LeaguePoints { get; init; }
}
