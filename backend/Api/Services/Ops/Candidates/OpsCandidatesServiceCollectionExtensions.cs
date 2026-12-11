namespace TrueMain.Services.Ops.Candidates;

public static class OpsCandidatesServiceCollectionExtensions
{
    /// <summary>Registers the discovery candidates' list, funnel, stock and queue latency.</summary>
    public static IServiceCollection AddTrueMainOpsCandidates(this IServiceCollection services)
    {
        services.AddScoped<CandidateQueryService>();
        services.AddScoped<CandidateFunnelQueryService>();
        services.AddScoped<CandidateStockQueryService>();
        services.AddScoped<CandidateQueueLatencyQueryService>();
        return services;
    }
}
