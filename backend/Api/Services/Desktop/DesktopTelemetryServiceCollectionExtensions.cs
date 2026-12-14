using TrueMain.Services.Ops.Desktop;

namespace TrueMain.Services.Desktop;

public static class DesktopTelemetryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the desktop app's telemetry: the write service behind <c>POST /desktop/telemetry</c>
    /// and <c>POST /internal/desktop/downloads</c>, and the read behind <c>GET /ops/desktop/usage</c>.
    /// The store is registered with the other Mongo stores, by <c>AddMongoLogging</c>.
    /// </summary>
    public static IServiceCollection AddTrueMainDesktopTelemetry(this IServiceCollection services)
    {
        services.AddScoped<DesktopTelemetryService>();
        services.AddScoped<DesktopUsageQueryService>();
        return services;
    }
}
