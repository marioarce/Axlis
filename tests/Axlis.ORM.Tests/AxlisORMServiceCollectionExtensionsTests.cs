using System.Reflection;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Extensions;
using Microsoft.Extensions.DependencyInjection;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Abstractions.NoOp;

namespace Axlis.ORM.Tests;

/// <summary>Tests for the dependency injection registrations made by <c>AddAxlisORM()</c>.</summary>
public sealed class AxlisORMServiceCollectionExtensionsTests
{
    /// <summary>A cache registered before <c>AddAxlisORM()</c> must not be replaced by the no-op fallback.</summary>
    [Fact]
    public void AddAxlisORM_CacheRegisteredBefore_KeepsRegisteredCache()
    {
        var cache = DispatchProxy.Create<ICacheService, CacheServiceStub>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(cache);

        services.AddAxlisORM();

        using var provider = services.BuildServiceProvider();
        Assert.Same(cache, provider.GetRequiredService<ICacheService>());
    }

    /// <summary>A cache registered after <c>AddAxlisORM()</c> must win over the no-op fallback.</summary>
    [Fact]
    public void AddAxlisORM_CacheRegisteredAfter_UsesRegisteredCache()
    {
        var cache = DispatchProxy.Create<ICacheService, CacheServiceStub>();
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddAxlisORM();
        services.AddSingleton(cache);

        using var provider = services.BuildServiceProvider();
        Assert.Same(cache, provider.GetRequiredService<ICacheService>());
    }

    /// <summary>Without any registered cache, the no-op fallback is used.</summary>
    [Fact]
    public void AddAxlisORM_NoCacheRegistered_UsesNoOpCache()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddAxlisORM();

        using var provider = services.BuildServiceProvider();
        Assert.IsType<NoOpCacheService>(provider.GetRequiredService<ICacheService>());
    }

    /// <summary>The language of the GraphQL options is a part of the cache keys.</summary>
    [Fact]
    public async Task AddAxlisORMGraphQL_Language_IsUsedInCacheKeys()
    {
        var cache = new InMemoryCacheService();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICacheService>(cache);
        services.AddAxlisORM();
        services.AddAxlisORMGraphQL(options => options.Language = "da-DK");
        using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<SitecoreItemCacheManager>().GetOrCreateAsync(
            "/home",
            () => Task.FromResult<IItem?>(new Item("ID", "/home", "home", null, 1, false, null, null, null, null)));

        Assert.All(cache.GetKeys(), key => Assert.Contains("da-dk", key));
        Assert.NotEmpty(cache.GetKeys());
    }

    /// <summary>Stand-in cache: these tests only check which instance is resolved, never its behavior.</summary>
    public class CacheServiceStub : DispatchProxy
    {
        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => throw new NotSupportedException();
    }
}
