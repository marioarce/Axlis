using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.LazyLoader;
using Axlis.ORM.Services;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.Tests;

/// <summary>Tests for what the facade and the lazy loader share through a real cache.</summary>
public sealed class ItemCachingTests
{
    private const string Id = "110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9";
    private const string Path = "/sitecore/content/home";

    private readonly CountingSitecoreService _service = new();
    private readonly SitecoreItemCacheManager _cache;
    private readonly SitecoreFacade _facade;

    /// <summary>Creates a facade over an in-memory cache.</summary>
    public ItemCachingTests()
    {
        var options = Options.Create(new AxlisOptions());
        _cache = new SitecoreItemCacheManager(new InMemoryCacheService(), options);
        _facade = new SitecoreFacade(_service, _cache, options);
    }

    /// <summary>A full fetch after a flat fetch gets the parent and children.</summary>
    [Fact]
    public async Task FullFetchAfterFlatFetch_HasParentAndChildren()
    {
        await _facade.GetItemFlatAsync<SampleItem>(Path);

        var item = await _facade.GetItemByPathAsync<SampleItem>(Path);

        Assert.NotNull(Inner(item).Parent);
        Assert.Single(Inner(item).Children!);
        Assert.Equal(1, _service.FlatFetches);
        Assert.Equal(1, _service.FullFetches);
    }

    /// <summary>The same applies when the full fetch uses the ID of an item that was fetched flat by path.</summary>
    [Fact]
    public async Task FullFetchByIdAfterFlatFetchByPath_HasParentAndChildren()
    {
        await _facade.GetItemFlatAsync<SampleItem>(Path);

        var item = await _facade.GetItemByIdAsync<SampleItem>(Id);

        Assert.NotNull(Inner(item).Parent);
    }

    /// <summary>The lazy loader needs the parent and children, so a flat entry is not enough for it.</summary>
    [Fact]
    public async Task LazyLoadAfterFlatFetch_HasParentAndChildren()
    {
        await _facade.GetItemFlatAsync<SampleItem>(Path);

        var item = new SitecoreItemLazyLoader(_service, _cache).LoadItem(Id);

        Assert.NotNull(item!.Parent);
        Assert.Single(item.Children!);
    }

    /// <summary>A flat request is answered by a full entry without another fetch.</summary>
    [Fact]
    public async Task FlatFetchAfterFullFetch_UsesFullEntry()
    {
        await _facade.GetItemByPathAsync<SampleItem>(Path);

        var item = await _facade.GetItemFlatAsync<SampleItem>(Path);

        Assert.NotNull(item);
        Assert.Equal(0, _service.FlatFetches);
    }

    /// <summary>All spellings of an ID or path lead to the same entry.</summary>
    [Theory]
    [InlineData("{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}")]
    [InlineData("110d559f-dea5-42ea-9c1c-8a5df7e70ef9")]
    [InlineData("110D559FDEA542EA9C1C8A5DF7E70EF9")]
    [InlineData("/Sitecore/Content/Home")]
    [InlineData("/sitecore/content/home/")]
    public async Task FetchWithAnotherSpelling_UsesSameEntry(string idOrPath)
    {
        await _facade.GetItemByPathAsync<SampleItem>(Path);

        await _facade.GetItemByIdAsync<SampleItem>(idOrPath);

        Assert.Equal(1, _service.FullFetches);
    }

    /// <summary>Invalidating an item by ID or by path removes all its entries.</summary>
    [Theory]
    [InlineData(Id)]
    [InlineData("{110d559f-dea5-42ea-9c1c-8a5df7e70ef9}")]
    [InlineData(Path)]
    public async Task InvalidateAsync_RemovesBothShapesAndBothAliases(string idOrPath)
    {
        await _facade.GetItemFlatAsync<SampleItem>(Path);
        await _facade.GetItemByPathAsync<SampleItem>(Path);

        await _cache.InvalidateAsync(idOrPath);

        await _facade.GetItemFlatAsync<SampleItem>(Path);
        await _facade.GetItemByIdAsync<SampleItem>(Id);
        Assert.Equal(2, _service.FlatFetches);
        Assert.Equal(2, _service.FullFetches);
    }

    /// <summary>A missing item is requested again every time.</summary>
    [Fact]
    public async Task MissingItem_IsNotCached()
    {
        await _facade.GetItemByPathAsync<SampleItem>("/missing");
        await _facade.GetItemByPathAsync<SampleItem>("/missing");

        Assert.Equal(2, _service.FullFetches);
    }

    /// <summary>Items of two languages can share a cache. Each application reads and removes only its own.</summary>
    [Fact]
    public async Task TwoLanguages_HaveSeparateEntries()
    {
        var store = new InMemoryCacheService();
        var english = BuildCache(store, "en");
        var danish = BuildCache(store, "da-DK");
        var englishItem = await english.GetOrCreateAsync(Path, () => _service.GetItemByPathAsync(Path));

        var danishItem = await danish.GetOrCreateAsync(Path, () => _service.GetItemByPathAsync(Path));
        Assert.NotSame(englishItem, danishItem);

        await danish.InvalidateAsync(Path);
        var newDanishItem = await danish.GetOrCreateAsync(Id, () => _service.GetItemByPathAsync(Path));
        Assert.NotSame(danishItem, newDanishItem);
        Assert.Same(englishItem, await english.GetOrCreateAsync(Id, () => _service.GetItemByPathAsync(Path)));
    }

    private static SitecoreItemCacheManager BuildCache(InMemoryCacheService store, string language)
        => new(
            store,
            Options.Create(new AxlisOptions()),
            Options.Create(new AxlisGraphQLOptions { Language = language }));

    private static IItem Inner(IExtendedItem? item) => item!.InnerItem!;

    private sealed class SampleItem : ExtendedItem { }

    /// <summary>Returns one item, with a parent and a child only for full fetches, and counts the calls.</summary>
    private sealed class CountingSitecoreService : ISitecoreService
    {
        public int FlatFetches { get; private set; }

        public int FullFetches { get; private set; }

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default)
        {
            FullFetches++;
            return Task.FromResult<IItem?>(path == "/missing" ? null : Build(full: true));
        }

        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default)
            => GetItemByPathAsync(id, ct);

        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default)
        {
            FlatFetches++;
            return Task.FromResult<IItem?>(Build(full: false));
        }

        private static Item Build(bool full)
        {
            var parent = new Item("PARENT", "/sitecore/content", "content", null, 1, true, null, null, null, null);
            var child = new Item("CHILD", Path + "/child", "child", null, 1, false, null, null, null, null);
            return new Item(
                Id, Path, "home", null, 1, true, null,
                full ? parent : null, null,
                full ? new List<Item> { child } : null,
                full ? 1 : null);
        }
    }
}
