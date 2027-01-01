using Axlis.ORM.SitecoreApi;
using Microsoft.Extensions.DependencyInjection;
using Sitecore.DependencyInjection;

namespace Axlis.ORM.Bridge.GlassMapper;

/// <summary>Registers the services of <c>Axlis.ORM.SitecoreApi</c>, unless the site did already.</summary>
public sealed class BridgeConfigurator : IServicesConfigurator
{
    /// <inheritdoc/>
    public void Configure(IServiceCollection serviceCollection)
    {
        if (serviceCollection.All(service => service.ServiceType != typeof(SitecoreApiItemSource)))
        {
            serviceCollection.AddAxlisORMSitecoreApi();
        }
    }
}
