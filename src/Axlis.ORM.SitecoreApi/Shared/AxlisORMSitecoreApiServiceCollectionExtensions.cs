using Axlis.ORM.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Axlis.ORM.SitecoreApi;

/// <summary>Extension methods for registering the Sitecore API source with <see cref="IServiceCollection"/>.</summary>
public static class AxlisORMSitecoreApiServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SitecoreApiItemSource"/>, also as the <see cref="IItemSource"/>, and
    /// <see cref="ISitecoreFacadeSync"/>. Call it from an <c>IServicesConfigurator</c> of the site.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddAxlisORMSitecoreApi(this IServiceCollection services)
        => services
            .AddSingleton<SitecoreApiItemSource>()
            .AddSingleton<IItemSource>(provider => provider.GetRequiredService<SitecoreApiItemSource>())
            .AddSingleton<ISitecoreFacadeSync, SitecoreApiFacade>();
}
