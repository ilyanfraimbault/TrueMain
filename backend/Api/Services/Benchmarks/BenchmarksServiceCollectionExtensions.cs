namespace TrueMain.Services.Benchmarks;

public static class BenchmarksServiceCollectionExtensions
{
    /// <summary>
    /// Registers the reads behind <c>/benchmarks/*</c>, the references the desktop app sets the player
    /// against: the overlay's pace and the dashboard's form tiles.
    /// </summary>
    public static IServiceCollection AddTrueMainBenchmarks(this IServiceCollection services)
    {
        services.AddScoped<PaceBenchmarkQueryService>();
        services.AddScoped<FormBenchmarkQueryService>();
        return services;
    }
}
