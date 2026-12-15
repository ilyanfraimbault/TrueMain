using MongoDB.Driver;
using Observability.Configuration;
using Observability.Logging;

namespace Observability.Ops;

/// <summary>
/// Mongo adapter for the published effective-configuration snapshots, modelled on
/// <see cref="Observability.Metrics.DbStorageSnapshotStore"/>: a direct-call store with no channel
/// and no sink, because there is exactly one write per process boot.
/// </summary>
internal sealed class EffectiveConfigurationStore(MongoLogContext context) : IEffectiveConfigurationStore
{
    private readonly EnsureOnce _indexes = new();

    public async Task<bool> UpsertAsync(EffectiveConfigurationSnapshot snapshot, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!context.IsActive)
        {
            return false;
        }

        await _indexes.RunAsync(EnsureIndexesAsync, ct);

        var filter = Builders<EffectiveConfigurationDocument>.Filter
            .Eq(doc => doc.ProcessName, snapshot.ProcessName);

        // $set, not $push: a snapshot is an absolute reading of one process, and the most
        // recent boot is the one that should win. ProcessName comes from the filter on insert.
        var update = Builders<EffectiveConfigurationDocument>.Update
            .Set(doc => doc.Environment, snapshot.Environment)
            .Set(doc => doc.Version, snapshot.Version)
            .Set(doc => doc.CapturedAtUtc, snapshot.CapturedAtUtc)
            .Set(doc => doc.Sections, snapshot.Sections.Select(ToDocument).ToList());

        await context.EffectiveConfigurations.UpdateOneAsync(
            filter, update, new UpdateOptions { IsUpsert = true }, ct);

        return true;
    }

    public async Task<IReadOnlyList<EffectiveConfigurationSnapshot>> GetAllAsync(CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return [];
        }

        var documents = await context.EffectiveConfigurations
            .Find(Builders<EffectiveConfigurationDocument>.Filter.Empty)
            .SortBy(doc => doc.ProcessName)
            .ToListAsync(ct);

        return documents.Select(ToSnapshot).ToList();
    }

    private static EffectiveConfigurationSectionDocument ToDocument(EffectiveConfigurationSection section) =>
        new()
        {
            Name = section.Name,
            Title = section.Title,
            Description = section.Description,
            Values = section.Values.Select(value => new EffectiveConfigurationValueDocument
            {
                Key = value.Key,
                Name = value.Name,
                Value = value.Value,
                ValueLabel = value.ValueLabel,
                Origin = value.Origin,
                Source = value.Source,
                Unit = value.Unit,
                Notice = value.Notice
            }).ToList()
        };

    private static EffectiveConfigurationSnapshot ToSnapshot(EffectiveConfigurationDocument document) =>
        new()
        {
            ProcessName = document.ProcessName,
            Environment = document.Environment,
            Version = document.Version,
            CapturedAtUtc = DateTime.SpecifyKind(document.CapturedAtUtc, DateTimeKind.Utc),
            Sections = document.Sections.Select(section => new EffectiveConfigurationSection
            {
                Name = section.Name,
                Title = section.Title,
                Description = section.Description,
                Values = section.Values.Select(value => new EffectiveConfigurationValue
                {
                    Key = value.Key,
                    Name = value.Name,
                    Value = value.Value,
                    ValueLabel = value.ValueLabel,
                    Origin = value.Origin,
                    Source = value.Source,
                    Unit = value.Unit,
                    Notice = value.Notice
                }).ToList()
            }).ToList()
        };

    /// <summary>
    /// Creates the supporting index for the <c>effective_configuration</c> collection
    /// idempotently: a unique ascending index on <c>processName</c>, which is the whole
    /// key — the collection holds exactly one document per process and every boot overwrites
    /// it. Unique so two overlapping ingestor containers during a redeploy cannot split a
    /// process into duplicate snapshots that the page would then render twice. No TTL: this is
    /// functional operator state, like <c>seed_requests</c>. Called by the store's first-use
    /// bootstrap; safe to re-run.
    /// </summary>
    private async Task EnsureIndexesAsync(CancellationToken ct)
    {
        await context.EffectiveConfigurations.Indexes.CreateOneAsync(
            new CreateIndexModel<EffectiveConfigurationDocument>(
                Builders<EffectiveConfigurationDocument>.IndexKeys.Ascending(doc => doc.ProcessName),
                new CreateIndexOptions { Name = "ux_process", Unique = true }),
            cancellationToken: ct);
    }
}
