using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Persistence;

public sealed class PaceSampledMatchRepository(TrueMainDbContext db)
{
    /// <summary>Those of <paramref name="matchIds"/> already in the ledger.</summary>
    public async Task<HashSet<string>> GetSampledAsync(IReadOnlyCollection<string> matchIds, CancellationToken ct)
    {
        if (matchIds.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var ids = await db.PaceSampledMatches
            .AsNoTracking()
            .Where(match => matchIds.Contains(match.MatchId))
            .Select(match => match.MatchId)
            .ToListAsync(ct);

        return ids.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Stages a ledger row; written by the next <c>SaveChangesAsync</c>.</summary>
    public void Add(PaceSampledMatch match)
        => db.PaceSampledMatches.Add(match);

    /// <summary>Deletes the rows sampled before <paramref name="cutoffUtc"/> and returns how many.</summary>
    public Task<int> DeleteSampledBeforeAsync(DateTime cutoffUtc, CancellationToken ct)
        => db.PaceSampledMatches
            .Where(match => match.SampledAtUtc < cutoffUtc)
            .ExecuteDeleteAsync(ct);
}
