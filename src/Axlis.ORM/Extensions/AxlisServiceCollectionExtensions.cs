using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Diagnostics;
using Axlis.ORM.GraphQL;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.LazyLoader;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Axlis.ORM.Site;
using Axlis.ORM.Transport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Abstractions.NoOp;

namespace Axlis.ORM.Extensions;

/// <summary>
/// Extension methods for registering Axlis.ORM services with <see cref="IServiceCollection"/>.
/// </summary>
public static class AxlisORMServiceCollectionExtensions
{
    /// <summary>
    /// Registers core Axlis.ORM services: <see cref="SitecoreItemCacheManager"/>,
    /// <see cref="IItemLazyLoader"/>, <see cref="ISitecoreFacade"/>, <see cref="IItemSource"/>, and the default
    /// <see cref="IAxlisDiagnosticsSink"/>.
    /// <para>
    /// All of them read through the registered <see cref="ISitecoreService"/>. To use another source, register
    /// another <see cref="ISitecoreService"/>. It can implement <see cref="IItemSource"/> too, to support
    /// languages and the other parts of an <see cref="ItemRequest"/>.
    /// </para>
    /// <para>
    /// Uses the registered <see cref="ICacheService"/>, whether it is added before or after this
    /// call, and falls back to the built-in <see cref="NoOpCacheService"/> if there is none.
    /// Call <see cref="AddAxlisORMGraphQL"/> to also register the data access layer.
    /// </para>
    /// <para>
    /// After building the <see cref="IServiceProvider"/>, call
    /// <see cref="UseAxlis(IServiceProvider)"/> if you also use items that did not come from the facade.
    /// </para>
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional delegate to configure <see cref="AxlisOptions"/>.</param>
    public static IServiceCollection AddAxlisORM(
        this IServiceCollection services,
        Action<AxlisOptions>? configure = null)
    {
        var opts = new OptionsBuilder<AxlisOptions>(services, Options.DefaultName);
        if (configure != null) opts.Configure(configure);

        // Register NoOpCacheService only when no ICacheService exists yet. The container resolves the
        // LAST registration of a service, so a plain AddSingleton here would replace a real cache
        // (e.g. AddCacheBitFaster(configuration) from PowerCSharp.Feature.Cache.BitFaster) that was
        // registered earlier. A real cache registered after this call wins as well.
        services.TryAddSingleton<ICacheService, NoOpCacheService>();

        // The service registered last wins, also when a project adds its own after AddAxlisORMGraphQL.
        services.AddSingleton<IItemSource>(sp => ServiceItemSource.From(sp.GetRequiredService<ISitecoreService>()));
        services.AddSingleton(CreateCacheManager);
        services.AddSingleton<IItemLazyLoader, SitecoreItemLazyLoader>();
        services.AddSingleton<IAxlisDiagnosticsSink, LoggerAxlisDiagnosticsSink>();
        services.AddSingleton<ISitecoreFacade, SitecoreFacade>();

        return services;
    }

    /// <summary>
    /// Registers the Axlis.ORM GraphQL data-access layer: <see cref="IGraphQLTransportFactory"/>,
    /// <see cref="ISitecoreService"/>, and the named <see cref="System.Net.Http.HttpClient"/>
    /// used by the default transport.
    /// <para>
    /// Call this <b>after</b> <see cref="AddAxlisORM"/> (or independently when only the
    /// service layer is needed without the facade).
    /// </para>
    /// <para>
    /// For several sites, set <see cref="AxlisGraphQLOptions.SiteEndpoints"/> and register an
    /// <see cref="ISiteResolver"/> or <see cref="ISiteContext"/> as a singleton. It is asked on every call.
    /// </para>
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional delegate to configure <see cref="AxlisGraphQLOptions"/>.</param>
    public static IServiceCollection AddAxlisORMGraphQL(
        this IServiceCollection services,
        Action<AxlisGraphQLOptions>? configure = null)
    {
        var opts = new OptionsBuilder<AxlisGraphQLOptions>(services, Options.DefaultName);
        if (configure != null) opts.Configure(configure);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<AxlisGraphQLOptions>, AxlisGraphQLOptionsValidator>());

        // Register the named HttpClient used by the default transport factory.
        // Base address and API key are applied from AxlisGraphQLOptions at runtime.
        services.AddHttpClient(HttpGraphQLTransportFactory.DefaultClientName,
            (sp, client) =>
            {
                var graphQLOpts = sp.GetRequiredService<IOptions<AxlisGraphQLOptions>>().Value;

                if (!string.IsNullOrEmpty(graphQLOpts.Endpoint))
                {
                    client.BaseAddress = new Uri(graphQLOpts.Endpoint);
                }

                if (!string.IsNullOrEmpty(graphQLOpts.ApiKey))
                {
                    client.DefaultRequestHeaders.TryAddWithoutValidation(
                        AxlisGraphQLOptions.ApiKeyHeaderName,
                        graphQLOpts.ApiKey);
                }

                client.Timeout = TimeSpan.FromSeconds(graphQLOpts.TimeoutSeconds);
            })
            // The client logs all request headers at trace level.
            .RedactLoggedHeaders([AxlisGraphQLOptions.ApiKeyHeaderName]);

        services.AddSingleton<IGraphQLTransportFactory, HttpGraphQLTransportFactory>();
        services.AddSingleton<ISitecoreService>(CreateSitecoreService);

        return services;
    }

    /// <summary>
    /// Sets the registered <see cref="IItemLazyLoader"/> as the loader for items that have none of their own.
    /// Items from <see cref="ISitecoreFacade"/> do not need this: each one loads its missing parent and children
    /// from the source that it came from. Items that were built or fetched in another way use this loader, which
    /// is shared by the whole process.
    /// </summary>
    /// <param name="serviceProvider">The built service provider.</param>
    /// <returns>The same <paramref name="serviceProvider"/> for chaining.</returns>
    public static IServiceProvider UseAxlis(this IServiceProvider serviceProvider)
    {
        var lazyLoader = serviceProvider.GetRequiredService<IItemLazyLoader>();
#pragma warning disable CS0618 // Kept until 1.0 for items without their own loader.
        ExtendedItem.Initialize(lazyLoader);
#pragma warning restore CS0618
        return serviceProvider;
    }

    // Built by hand, because the site services are optional: the container would skip the constructor that takes them
    // when only one of them is registered.
    private static SitecoreService CreateSitecoreService(IServiceProvider serviceProvider)
        => new(
            serviceProvider.GetRequiredService<IGraphQLTransportFactory>(),
            serviceProvider.GetRequiredService<IOptions<AxlisGraphQLOptions>>(),
            serviceProvider.GetService<ISiteResolver>(),
            serviceProvider.GetService<ISiteContext>(),
            serviceProvider.GetService<ILogger<SitecoreService>>());

    private static SitecoreItemCacheManager CreateCacheManager(IServiceProvider serviceProvider)
    {
        var manager = new SitecoreItemCacheManager(
            serviceProvider.GetRequiredService<ICacheService>(),
            serviceProvider.GetRequiredService<IOptions<AxlisOptions>>(),
            serviceProvider.GetRequiredService<IOptions<AxlisGraphQLOptions>>(),
            serviceProvider.GetService<ILogger<SitecoreItemCacheManager>>());

        manager.UseSource(() => serviceProvider.GetService<ISitecoreService>() is null
            ? null
            : serviceProvider.GetRequiredService<IItemSource>());
        return manager;
    }
}
