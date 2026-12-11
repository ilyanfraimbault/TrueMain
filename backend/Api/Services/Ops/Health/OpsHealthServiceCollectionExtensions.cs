using Microsoft.Extensions.DependencyInjection.Extensions;
using TrueMain.Configuration;
using TrueMain.ReadModels.Ops;
using TrueMain.Options;
using TrueMain.Services.Ops.Alerting;

namespace TrueMain.Services.Ops.Health;

public static class OpsHealthServiceCollectionExtensions
{
    /// <summary>
    /// Registers the whole-system reads the admin portal opens on (<c>OpsOverviewController</c>)
    /// and the region-balance panel beside the cockpit.
    ///
    /// <para>
    /// The cockpit and the Overview counters are both read through their warm cache
    /// (<see cref="WarmCachedRead{T}"/>): the cockpit is re-asked every 30 s by every open admin tab (#1411), the
    /// Overview on every visit, so callers get the cached, single-flighted payload and only
    /// that cache reaches the computation itself (#1427, #2301). Both are kept warm in the
    /// background while someone reads them (#2305).
    /// </para>
    /// </summary>
    public static IServiceCollection AddTrueMainOpsHealth(this IServiceCollection services)
    {
        services.AddMainAnalysisOptions();
        services.TryAddSingleton(typeof(Measurements<>));
        services.AddApiOptions<PipelineHealthOptions>();
        services.AddApiOptions<StorageHistoryOptions>();
        services.AddWarmCachedRead<PipelineHealthQueryService, PipelineHealthReadModel>(
            CockpitPayloads.PipelineHealth,
            (inner, ct) => inner.GetAsync(ct),
            ownerAwaitsToCompletion: true);
        services.AddScoped<IRegionBalanceQueryService, RegionBalanceQueryService>();
        // The Overview owns its contexts (one per parallel read, from the factory), so no
        // request scope has to outlive its pass.
        services.AddWarmCachedRead<OverviewQueryService, OverviewReadModel>(
            CockpitPayloads.Overview,
            (inner, ct) => inner.GetAsync(ct),
            ownerAwaitsToCompletion: false);

        // The alerter reads the cockpit's payload above, so it is registered with it (#2292).
        services.AddTrueMainHealthAlerting();
        return services;
    }
}
