using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// When the ingestor's aggregation lane last published champion numbers.
/// </summary>
public interface IChampionAggregationStamp
{
    /// <summary>
    /// The newest aggregation timestamp, or <see langword="null"/> when nothing has
    /// been aggregated yet.
    /// </summary>
    Task<DateTime?> GetLatestAsync(CancellationToken ct);
}

/// <summary>
/// Reads the stamp from <c>champion_aggregate_scopes</c>, whose every row the pattern aggregation
/// re-stamps as it writes it.
/// </summary>
/// <remarks>
/// Not cached here: <see cref="ChampionReadCache"/> owns the caching and single flight around this
/// call, the one place that decides how often it is asked. It must stay cheap enough for that: a
/// <c>max()</c> over one column, not something that grows with traffic.
/// </remarks>
public sealed class ChampionAggregationStamp(TrueMainDbContext db) : IChampionAggregationStamp
{
    /// <inheritdoc />
    public Task<DateTime?> GetLatestAsync(CancellationToken ct)
        => db.ChampionAggregateScopes
            .AsNoTracking()
            .MaxAsync(scope => (DateTime?)scope.AggregatedAtUtc, ct);
}
