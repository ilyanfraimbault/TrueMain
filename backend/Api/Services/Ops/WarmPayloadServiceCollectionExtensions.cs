using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace TrueMain.Services.Ops;

internal static class WarmPayloadServiceCollectionExtensions
{
    /// <summary>
    /// Hands <paramref name="payload"/> to the <see cref="CockpitCacheRefresher"/> (#2305),
    /// registered on the first call. <paramref name="compute"/> runs in a scope the refresher
    /// creates, so it resolves the <em>uncached</em> service — its <see cref="WarmCachedRead{T}"/> would
    /// only answer from the cache it is meant to refill.
    /// </summary>
    public static IServiceCollection AddWarmPayload<T>(
        this IServiceCollection services,
        WarmPayload<T> payload,
        Func<IServiceProvider, Task<T>> compute)
        where T : class
    {
        services.AddSingleton(new WarmPayloadTarget(
            payload,
            provider => payload.RefreshAsync(
                provider.GetRequiredService<IMemoryCache>(),
                () => compute(provider),
                provider.GetRequiredService<TimeProvider>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, CockpitCacheRefresher>());
        return services;
    }

    /// <summary>
    /// A read callers get through <see cref="WarmCachedRead{T}"/>, kept warm in the background:
    /// registers <typeparamref name="TInner"/> (the computation) for <paramref name="read"/>, the
    /// <see cref="WarmCachedRead{T}"/> over it, and <paramref name="payload"/> for the refresher.
    /// <paramref name="ownerAwaitsToCompletion"/> is the reader's: set it when
    /// <typeparamref name="TInner"/> reads through the request's scoped <c>DbContext</c>.
    /// </summary>
    public static IServiceCollection AddWarmCachedRead<TInner, T>(
        this IServiceCollection services,
        WarmPayload<T> payload,
        Func<TInner, CancellationToken, Task<T>> read,
        bool ownerAwaitsToCompletion)
        where TInner : class
        where T : class
    {
        services.AddScoped<TInner>();
        services.AddScoped(provider => new WarmCachedRead<T>(
            payload,
            () => read(provider.GetRequiredService<TInner>(), CancellationToken.None),
            provider.GetRequiredService<IMemoryCache>(),
            provider.GetRequiredService<TimeProvider>(),
            ownerAwaitsToCompletion));
        return services.AddWarmPayload(
            payload,
            provider => read(provider.GetRequiredService<TInner>(), CancellationToken.None));
    }
}
