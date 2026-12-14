
namespace TrueMain.Services.Ops.Navigation;

public static class OpsNavigationServiceCollectionExtensions
{
    /// <summary>Registers the admin sidebar's summary read (<c>GET /ops/nav-summary</c>).</summary>
    public static IServiceCollection AddTrueMainOpsNavigation(this IServiceCollection services)
    {
        services.AddScoped<NavSummaryQueryService>();
        return services;
    }
}
