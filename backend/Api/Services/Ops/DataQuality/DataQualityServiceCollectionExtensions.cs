using Microsoft.Extensions.DependencyInjection.Extensions;
using TrueMain.Configuration;
using TrueMain.ReadModels.Ops;
using TrueMain.Options;

namespace TrueMain.Services.Ops.DataQuality;

public static class DataQualityServiceCollectionExtensions
{
    /// <summary>
    /// Registers the query services behind <c>OpsDataQualityController</c>. The detector suite
    /// is read through its warm cache and kept warm in the background (#2305); only that cache
    /// and the refresher reach the detectors themselves.
    /// </summary>
    public static IServiceCollection AddTrueMainDataQuality(this IServiceCollection services)
    {
        services.AddMainAnalysisOptions();
        services.TryAddSingleton(typeof(Measurements<>));
        services.AddApiOptions<DataQualityDetectorOptions>();
        services.AddScoped<IIncompleteMatchesQueryService, IncompleteMatchesQueryService>();
        services.AddScoped<IMatchDataQualityDetailQueryService, MatchDataQualityDetailQueryService>();
        services.AddWarmCachedRead<DataQualityDetectorsQueryService, DataQualityDetectorsReadModel>(
            CockpitPayloads.DataQualityDetectors,
            (inner, ct) => inner.GetDetectorsAsync(ct),
            ownerAwaitsToCompletion: true);
        return services;
    }
}
