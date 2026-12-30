using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;

namespace Axlis.ORM.Tests;

/// <summary>Tests for item requests through the facade, the cache and the container.</summary>
public sealed class ItemRequestTests
{
    private const string Path = "/sitecore/content/home";
    private const string Id = "110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9";

    private readonly InMemoryCacheService _store = new();
    private readonly LanguageSource _source = new();
    private readonly SitecoreItemCacheManager _cache;
    private readonly SitecoreFacade _facade;

    /// <summary>Creates a facade over a source with languages.</summary>
    public ItemRequestTests()
    {
        var options = Options.Create(new AxlisOptions());
        _cache = new SitecoreItemCacheManager(_store, options);
        _facade = new SitecoreFacade(_source, _cache, options);
    }

    private static ItemRequest Danish => new(Path) { Language = "da" };

    /// <summary>One path in two languages gives two items and two cache entries.</summary>
    [Fact]
    public async Task GetItemAsync_TwoLanguages_AreTwoItems()
    {
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("full da", (await _facade.GetItemAsync<SampleItem>(Danish))?.Name);
            Assert.Equal("full en", (await _facade.GetItemByPathAsync<SampleItem>(Path))?.Name);
            Assert.Equal("full en", (await _facade.GetItemWithResultAsync<SampleItem>(new ItemRequest(Path))).Value?.Name);
        }

        Assert.Equal(2, _source.Fetches);

        // By path and by ID for each language.
        Assert.Equal(4, _store.GetKeys().Count);
    }

    /// <summary>Several requests keep their order, and are stored for later single requests.</summary>
    [Fact]
    public async Task GetItemsAsync_MixedRequests_KeepsTheOrder()
    {
        ItemRequest[] requests = [Danish, new(Path), new("/missing"), new(Path) { Shape = ItemShape.Flat }];

        var items = await _facade.GetItemsAsync<SampleItem>(requests);
        var result = await _facade.GetItemsWithResultAsync<SampleItem>(requests);

        string?[] expected = ["full da", "full en", null, "flat en"];
        Assert.Equal(expected, items.Select(item => item?.Name));
        Assert.Equal(expected, result.Value!.Select(item => item?.Name));
        Assert.Contains("/missing", Assert.Single(result.Diagnostics!.Events).Message);

        await _facade.GetItemAsync<SampleItem>(Danish);
        Assert.Equal(0, _source.Fetches);
    }

    /// <summary>An unsupported part is an error in every method. It never looks like a missing item.</summary>
    [Fact]
    public async Task UnsupportedPart_Throws()
    {
        var request = new ItemRequest(Path) { Version = 2 };

        await Assert.ThrowsAsync<NotSupportedException>(() => _facade.GetItemAsync<SampleItem>(request));
        await Assert.ThrowsAsync<NotSupportedException>(() => _facade.GetItemWithResultAsync<SampleItem>(request));
        await Assert.ThrowsAsync<NotSupportedException>(() => _facade.GetItemsAsync<SampleItem>([Danish, request]));
        await Assert.ThrowsAsync<NotSupportedException>(() => _facade.GetItemsWithResultAsync<SampleItem>([Danish, request]));
        await Assert.ThrowsAsync<NotSupportedException>(() => _cache.InvalidateAsync(request));
    }

    /// <summary>A missing text gives no item, as before, and does not affect the other items.</summary>
    [Fact]
    public async Task MissingText_FindsNothing()
    {
        Assert.Null(await _facade.GetItemByPathAsync<SampleItem>(null!));
        Assert.False((await _facade.GetItemByIdWithResultAsync<SampleItem>(null!)).HasValue);
        Assert.Equal([null, "full en"], (await _facade.GetItemsByPathsAsync<SampleItem>([null!, Path])).Select(item => item?.Name));
    }

    /// <summary>The request is resolved before the call returns, so on the thread of the caller.</summary>
    [Fact]
    public async Task GetItemAsync_ResolvesOnTheCallingThread()
    {
        var gate = new TaskCompletionSource();
        _store.BeforeSet = () => gate.Task;
        _source.CurrentLanguage = "da";

        var single = _facade.GetItemByPathAsync<SampleItem>(Path);
        var several = _facade.GetItemsByPathsAsync<SampleItem>([Path]);
        _source.CurrentLanguage = "en";
        gate.SetResult();

        Assert.Equal("full da", (await single)?.Name);
        Assert.Equal("full da", Assert.Single(await several)?.Name);
        Assert.All(_store.GetKeys(), key => Assert.Contains("|2:da|", key));
    }

    /// <summary>Simultaneous requests that write the language in another letter case share one fetch.</summary>
    [Fact]
    public async Task GetItemAsync_OtherLetterCase_SharesTheFetch()
    {
        var gate = new TaskCompletionSource();
        _store.BeforeSet = () => gate.Task;

        var first = _facade.GetItemAsync<SampleItem>(new ItemRequest(Path) { Language = "da-DK" });
        var second = _facade.GetItemAsync<SampleItem>(new ItemRequest(Path) { Language = "da-dk" });
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, _source.Fetches);
    }

    /// <summary>A request removes one language. A text removes the current language of the source.</summary>
    [Fact]
    public async Task InvalidateAsync_RemovesOneLanguage()
    {
        _source.CurrentLanguage = "sv";
        await _facade.GetItemAsync<SampleItem>(Danish);
        await _facade.GetItemByPathAsync<SampleItem>(Path);

        await _cache.InvalidateAsync(new ItemRequest(Id) { Language = "da" });
        Assert.All(_store.GetKeys(), key => Assert.Contains("|2:sv|", key));
        Assert.Equal(2, _store.GetKeys().Count);

        await _cache.InvalidateAsync(Path);
        Assert.Empty(_store.GetKeys());
    }

    /// <summary>A service of the project is used, whether the GraphQL service was registered before it or not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CustomService_IsUsed(bool withGraphQL)
    {
        var services = BuildServices(withGraphQL);
        services.AddSingleton<ISitecoreService, OldService>();
        using var provider = services.BuildServiceProvider();
        var facade = provider.GetRequiredService<ISitecoreFacade>();

        Assert.Equal("path", (await facade.GetItemByPathAsync<SampleItem>(Path))?.Name);
        Assert.Equal("id", (await facade.GetItemByIdAsync<SampleItem>("not-a-guid"))?.Name);
        Assert.Equal("flat", (await facade.GetItemFlatAsync<SampleItem>("/flat"))?.Name);
        Assert.Equal("batch", Assert.Single(await facade.GetItemsByPathsAsync<SampleItem>(["/several"]))?.Name);
        Assert.Equal(
            ["flat", "batch"],
            (await facade.GetItemsAsync<SampleItem>([new("/x") { Shape = ItemShape.Flat }, new("/y")])).Select(item => item?.Name));
        Assert.Equal("id", provider.GetRequiredService<IItemLazyLoader>().LoadItem(Id)?.Name);

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => facade.GetItemAsync<SampleItem>(Danish));
        Assert.Contains(nameof(OldService), exception.Message);

        // The keys of the facade and of the cache manager match.
        await provider.GetRequiredService<SitecoreItemCacheManager>().InvalidateAsync("/flat");
        Assert.DoesNotContain(_store.GetKeys(), key => key.EndsWith("/flat", StringComparison.Ordinal));
    }

    /// <summary>The container gives the registered service itself when it is an item source.</summary>
    [Fact]
    public void ItemSource_IsTheRegisteredService()
    {
        var services = BuildServices(withGraphQL: true);
        services.AddSingleton<ISitecoreService>(_source);
        using var provider = services.BuildServiceProvider();

        Assert.Same(_source, provider.GetRequiredService<IItemSource>());
    }

    private ServiceCollection BuildServices(bool withGraphQL)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICacheService>(_store);
        services.AddAxlisORM();
        if (withGraphQL)
        {
            services.AddAxlisORMGraphQL();
        }

        return services;
    }

    private static Item BuildItem(string id, string path, string name)
        => new(id, path, name, name, 1, false, null, null, null, null);

    private sealed class SampleItem : ExtendedItem { }

    /// <summary>A service from before item sources. It needs the cache manager, which must not be a circle.</summary>
    private sealed class OldService(SitecoreItemCacheManager cache) : ISitecoreService
    {
        public SitecoreItemCacheManager Cache { get; } = cache;

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default)
            => Task.FromResult<IItem?>(BuildItem("P", path, "path"));

        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default)
            => Task.FromResult<IItem?>(BuildItem(id, "/by-id", "id"));

        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => Task.FromResult<IDictionary<string, IItem?>>(
                paths.ToDictionary(path => path, path => (IItem?)BuildItem("B", path, "batch")));

        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default)
            => Task.FromResult<IItem?>(BuildItem("F", path, "flat"));
    }

    /// <summary>A source with languages. Items are named after the shape and language they were asked for with.</summary>
    private sealed class LanguageSource : IItemSource, ISitecoreService
    {
        public string CurrentLanguage { get; set; } = "en";

        /// <summary>The number of requests for a single item.</summary>
        public int Fetches { get; private set; }

        public string Name => "test";

        public ItemSourceCapabilities Capabilities => ItemSourceCapabilities.Language;

        public ItemRequest Resolve(ItemRequest request) => request.Version == null
            ? new ItemRequest(request.IdOrPath) { Language = request.Language ?? CurrentLanguage, Shape = request.Shape }
            : throw new NotSupportedException();

        public Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
        {
            Fetches++;
            return Task.FromResult(Find(request));
        }

        public Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<IItem?>>(requests.Select(Find).ToList());

        public Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => throw new NotSupportedException();

        private static IItem? Find(ItemRequest request) => request.IdOrPath == Path
            ? BuildItem(Id, Path, $"{request.Shape.ToString().ToLowerInvariant()} {request.Language}")
            : null;
    }
}
