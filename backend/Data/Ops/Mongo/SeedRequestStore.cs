using System.Text.RegularExpressions;
using Core.Truemains;
using Data.Entities;
using Data.Logging.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Data.Ops.Mongo;

/// <summary>
/// Mongo adapter for the seed-request queue. The claim (Pending→Resolving) is a
/// single guarded update — the same no-TOCTOU semantics the Postgres
/// <c>ExecuteUpdate</c> gave — and the Riot-ID idempotency lookup uses a
/// strength-2 collation (case-insensitive, accent-sensitive) instead of the
/// escaped-ILIKE dance the SQL implementation needed.
/// </summary>
internal sealed class SeedRequestStore(MongoLogContext context) : ISeedRequestStore
{
    /// <summary>
    /// Case-insensitive but accent-sensitive equality, matching Postgres ILIKE's
    /// simple case folding closely enough for Riot IDs.
    /// </summary>
    private static readonly Collation CaseInsensitive = new("en", strength: CollationStrength.Secondary);

    /// <summary>
    /// Newest-first; id breaks ties so paging is stable when several documents
    /// share a RequestedAtUtc — which a bulk seeder run makes routine rather than
    /// exceptional, and without which a row could appear on two pages or on none.
    /// </summary>
    private static readonly SortDefinition<SeedRequestDocument> NewestFirst =
        Builders<SeedRequestDocument>.Sort
            .Descending(doc => doc.RequestedAtUtc)
            .Descending(doc => doc.Id);

    private readonly EnsureOnce _indexes = new();

    public async Task InsertAsync(SeedRequestDocument request, CancellationToken ct)
    {
        ThrowIfInactive();
        await EnsureIndexesOnceAsync(ct);
        await context.SeedRequests.InsertOneAsync(request, cancellationToken: ct);
    }

    public async Task<SeedRequestDocument?> FindUnprocessedByRiotIdAsync(
        string gameName,
        string tagLine,
        string platformId,
        CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return null;
        }

        await EnsureIndexesOnceAsync(ct);

        var builder = Builders<SeedRequestDocument>.Filter;
        var filter = builder.In(doc => doc.Status, [SeedRequestStatus.Pending, SeedRequestStatus.Resolving])
            & builder.Eq(doc => doc.PlatformId, platformId)
            & builder.Eq(doc => doc.GameName, gameName)
            & builder.Eq(doc => doc.TagLine, tagLine);

        return await context.SeedRequests
            .Find(filter, new FindOptions { Collation = CaseInsensitive })
            .SortBy(doc => doc.RequestedAtUtc)
            .Limit(1)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<SeedRequestDocument?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return null;
        }

        return await context.SeedRequests
            .Find(doc => doc.Id == id)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<SeedRequestDocument>> GetRecentAsync(
        SeedRequestStatus? status,
        string? search,
        int limit,
        CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return [];
        }

        await EnsureIndexesOnceAsync(ct);

        return await context.SeedRequests
            .Find(BuildFilter(status, search, platformId: null))
            .Sort(NewestFirst)
            .Limit(limit)
            .ToListAsync(ct);
    }

    public async Task<SeedRequestPage> GetPageAsync(
        SeedRequestStatus? status,
        string? search,
        string? platformId,
        int skip,
        int take,
        CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return new SeedRequestPage([], 0);
        }

        await EnsureIndexesOnceAsync(ct);

        var filter = BuildFilter(status, search, platformId);

        // Counted before the page is read, with the same filter and no skip/take.
        // CountDocuments rather than EstimatedDocumentCount: the latter ignores the
        // filter entirely and would report the whole collection for every filtered
        // view, which is exactly the number the pager must not show.
        var total = await context.SeedRequests.CountDocumentsAsync(filter, cancellationToken: ct);

        var requests = await context.SeedRequests
            .Find(filter)
            .Sort(NewestFirst)
            .Skip(skip)
            .Limit(take)
            .ToListAsync(ct);

        return new SeedRequestPage(requests, total);
    }

    public async Task<IReadOnlyList<SeedRequestDocument>> GetPendingAsync(int batchSize, CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return [];
        }

        await EnsureIndexesOnceAsync(ct);

        return await context.SeedRequests
            .Find(doc => doc.Status == SeedRequestStatus.Pending)
            // Oldest-first so the backlog drains fairly (FIFO).
            .Sort(Builders<SeedRequestDocument>.Sort
                .Ascending(doc => doc.RequestedAtUtc)
                .Ascending(doc => doc.Id))
            .Limit(batchSize)
            .ToListAsync(ct);
    }

    public async Task<bool> ClaimAsync(Guid id, CancellationToken ct)
    {
        ThrowIfInactive();

        // Atomic claim: flip Pending → Resolving in one guarded update so two
        // concurrent runs can't both pick the same request.
        return await TransitionAsync(
            id,
            SeedRequestStatus.Resolving,
            Builders<SeedRequestDocument>.Update.Set(doc => doc.Status, SeedRequestStatus.Resolving),
            ct);
    }

    public async Task<bool> ResetResolvingToPendingAsync(Guid id, CancellationToken ct)
    {
        ThrowIfInactive();

        return await TransitionAsync(
            id,
            SeedRequestStatus.Pending,
            Builders<SeedRequestDocument>.Update.Set(doc => doc.Status, SeedRequestStatus.Pending),
            ct);
    }

    public async Task<long> ReturnOrphanedClaimsAsync(CancellationToken ct)
    {
        if (!context.IsActive)
        {
            // A boot step: nothing to give back when there is no queue, and failing the
            // ingestor's startup over it would be worse than the stranded request it fixes.
            return 0;
        }

        // Every Resolving request is a claim. The ingestor lane that owns ManualSeed is
        // single-instance, so at its boot none of them can belong to a live run: each was
        // stranded by a predecessor killed between its claim and its terminal write, and
        // until given back it is invisible to GetPendingAsync and keeps answering the
        // create endpoint's idempotency check — that Riot ID could never be seeded again.
        var result = await context.SeedRequests.UpdateManyAsync(
            Builders<SeedRequestDocument>.Filter.In(
                doc => doc.Status, SeedRequestTransitions.SourcesOf(SeedRequestStatus.Pending)),
            Builders<SeedRequestDocument>.Update.Set(doc => doc.Status, SeedRequestStatus.Pending),
            cancellationToken: ct);

        return result.ModifiedCount;
    }

    public async Task<bool> MarkIngestedAsync(
        Guid id,
        string resolvedPuuid,
        Guid? resolvedRiotAccountId,
        DateTime processedAtUtc,
        CancellationToken ct)
    {
        ThrowIfInactive();

        return await TransitionAsync(
            id,
            SeedRequestStatus.Ingested,
            Builders<SeedRequestDocument>.Update
                .Set(doc => doc.Status, SeedRequestStatus.Ingested)
                .Set(doc => doc.Error, null)
                .Set(doc => doc.ResolvedPuuid, resolvedPuuid)
                .Set(doc => doc.ResolvedRiotAccountId, resolvedRiotAccountId)
                .Set(doc => doc.ProcessedAtUtc, processedAtUtc),
            ct);
    }

    public async Task<bool> MarkFailedAsync(Guid id, string? error, DateTime processedAtUtc, CancellationToken ct)
    {
        ThrowIfInactive();

        return await TransitionAsync(
            id,
            SeedRequestStatus.Failed,
            Builders<SeedRequestDocument>.Update
                .Set(doc => doc.Status, SeedRequestStatus.Failed)
                .Set(doc => doc.Error, error)
                .Set(doc => doc.ProcessedAtUtc, processedAtUtc),
            ct);
    }

    public async Task<SeedRequestDocument?> GetLatestResolvedForAccountAsync(
        string puuid,
        string platformId,
        CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return null;
        }

        return await context.SeedRequests
            .Find(doc => doc.ResolvedPuuid == puuid && doc.PlatformId == platformId)
            // Newest-first in case the same Riot ID was seeded more than once.
            .Sort(Builders<SeedRequestDocument>.Sort
                .Descending(doc => doc.RequestedAtUtc)
                .Descending(doc => doc.Id))
            .Limit(1)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// The filter shared by the unpaged scan and the paged read, so the two cannot
    /// drift into disagreeing about what a search matches.
    /// </summary>
    private static FilterDefinition<SeedRequestDocument> BuildFilter(
        SeedRequestStatus? status,
        string? search,
        string? platformId)
    {
        var builder = Builders<SeedRequestDocument>.Filter;
        var filter = builder.Empty;

        if (status is not null)
        {
            filter &= builder.Eq(doc => doc.Status, status.Value);
        }

        if (!string.IsNullOrWhiteSpace(platformId))
        {
            // Stored canonical (upper-case, from PlatformId.TryParse on the write
            // path), so an exact match is right and avoids a collation scan.
            filter &= builder.Eq(doc => doc.PlatformId, platformId.Trim().ToUpperInvariant());
        }

        var (namePart, tagPart) = RiotIdSearchTerm.Split(search);

        if (tagPart is not null)
        {
            // The term carries a '#', so it is a Riot ID and the two halves are
            // matched against the two fields they name. Anything else would find
            // nothing at all: no document stores the joined "Name#TAG" string.
            filter &= builder.Regex(doc => doc.TagLine, Contains(tagPart));

            if (namePart is not null)
            {
                filter &= builder.Regex(doc => doc.GameName, Contains(namePart));
            }
        }
        else if (namePart is not null)
        {
            // No '#': the term is one fragment, matched against either field so a
            // bare tag ("KR1") still finds its rows.
            var regex = Contains(namePart);
            filter &= builder.Regex(doc => doc.GameName, regex) | builder.Regex(doc => doc.TagLine, regex);
        }

        return filter;
    }

    /// <summary>
    /// Case-insensitive contains-match. Regex-escaped so a user typing '.' or
    /// '*' searches literally (the ILIKE-escaping equivalent).
    /// </summary>
    private static BsonRegularExpression Contains(string fragment)
        => new(Regex.Escape(fragment), "i");

    /// <summary>
    /// One guarded write: applies <paramref name="update"/> only while the request is in a
    /// status <see cref="SeedRequestTransitions"/> allows to move to <paramref name="to"/>, so
    /// the check and the write are one atomic operation (#2474). False when the request is in
    /// any other status, or gone.
    /// </summary>
    private async Task<bool> TransitionAsync(
        Guid id,
        SeedRequestStatus to,
        UpdateDefinition<SeedRequestDocument> update,
        CancellationToken ct)
    {
        var builder = Builders<SeedRequestDocument>.Filter;
        var result = await context.SeedRequests.UpdateOneAsync(
            builder.Eq(doc => doc.Id, id) & builder.In(doc => doc.Status, SeedRequestTransitions.SourcesOf(to)),
            update,
            cancellationToken: ct);

        return result.ModifiedCount > 0;
    }

    private void ThrowIfInactive()
    {
        if (!context.IsActive)
        {
            // Seed requests are functional data, not telemetry: silently dropping
            // an operator's request would be worse than failing loudly.
            throw new InvalidOperationException(
                "Seed requests require MongoDB (MongoLogging is disabled or has no ConnectionString).");
        }
    }

    private Task EnsureIndexesOnceAsync(CancellationToken ct) => _indexes.RunAsync(EnsureIndexesAsync, ct);

    /// <summary>
    /// Creates the supporting indexes for the <c>seed_requests</c> collection
    /// idempotently: a descending <c>(requestedAtUtc, _id)</c> compound for the
    /// newest-first admin listing, a <c>(status, requestedAtUtc)</c> compound for
    /// the Pending FIFO scan, and a <c>(resolvedPuuid, platformId)</c> compound
    /// (sparse — only ingested requests carry the PUUID) for the candidate-detail
    /// lookup. No TTL: seed requests are functional history. Called by the store's
    /// first-use bootstrap; safe to re-run.
    /// </summary>
    private async Task EnsureIndexesAsync(CancellationToken ct)
    {
        var models = new List<CreateIndexModel<SeedRequestDocument>>
        {
            new(Builders<SeedRequestDocument>.IndexKeys
                    .Descending(doc => doc.RequestedAtUtc)
                    .Descending(doc => doc.Id),
                new CreateIndexOptions { Name = "ix_requested_desc" }),
            new(Builders<SeedRequestDocument>.IndexKeys
                    .Ascending(doc => doc.Status)
                    .Ascending(doc => doc.RequestedAtUtc),
                new CreateIndexOptions { Name = "ix_status_requested" }),
            new(Builders<SeedRequestDocument>.IndexKeys
                    .Ascending(doc => doc.ResolvedPuuid)
                    .Ascending(doc => doc.PlatformId),
                new CreateIndexOptions { Name = "ix_resolved_puuid", Sparse = true }),
            // The admin list's region filter (#1166). Platform first, then the list's
            // own sort key, so a region-scoped page is served from the index instead of
            // scanning a collection the weekly OTP seeder now grows by tens of
            // thousands of documents a run.
            new(Builders<SeedRequestDocument>.IndexKeys
                    .Ascending(doc => doc.PlatformId)
                    .Descending(doc => doc.RequestedAtUtc),
                new CreateIndexOptions { Name = "ix_platform_requested" })
        };

        await context.SeedRequests.Indexes.CreateManyAsync(models, ct);
    }
}
