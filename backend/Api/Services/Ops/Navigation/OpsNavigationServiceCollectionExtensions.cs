
namespace TrueMain.Services.Ops.Navigation;

public static class OpsNavigationServiceCollectionExtensions
{
    /// <summary>Registers the admin sidebar's summary read (<c>GET /ops/nav-summary</c>, #2294).</summary>
    public static IServiceCollection AddTrueMainOpsNavigation(this IServiceCollection services)
    {
        services.AddScoped<INavSummaryQueryService, NavSummaryQueryService>();
        return services;
    }
}
