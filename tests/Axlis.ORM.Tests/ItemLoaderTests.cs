using System.Collections.Concurrent;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.LazyLoader;
using Axlis.ORM.Results;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.Tests;

/// <summary>Tests for fetched items that load their own missing parents and children, without any shared state.</summary>
public sealed class ItemLoaderTests
{
    /// <summary>Items of two sources in one process each load from their own source.</summary>
    [Fact]
    public async Task TwoSources_LoadTheirOwnParts()
    {
        var first = new Site("first");
        var second = new Site("second");

        var items = await Task.WhenAll(new[] { first, second, first, second }.Select(site => Task.Run(
            () => site.Facade.GetItemFlatAsync<SampleItem>("home"))));

        Assert.Equal(["first en", "second en", "first en", "second en"], items.Select(item => item!.Axes.Parent?.Name));
        Assert.All(items, item => Assert.Equal(["C0", "C1", "C2"], item!.Axes.Children!.Select(child => child.Id)));
        Assert.All(items[0]!.Axes.Children!, child => Assert.Equal("first en", child.Name));
    }

    /// <summary>What is loaded later has the language, site and database of the item, at any distance.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadedLater_HasTheLanguageOfTheItem(bool asBatch)
    {
        var site = new Site("test");
        var request = new ItemRequest("home") { Language = "da", Site = "shop", Database = "web", Shape = ItemShape.Flat };

        var item = asBatch
            ? (await site.Facade.GetItemsAsync<SampleItem>([request])).Single()
            : await site.Facade.GetItemAsync<SampleItem>(request);
        site.Source.CurrentLanguage = "sv";

        Assert.Equal("test da", item!.Axes.Parent!.Name);
        Assert.Equal("test da", item.Axes.Parent.Axes.Parent!.Axes.Parent!.Name);
        Assert.Equal("test da", item.Axes.Children![2].Name);
        Assert.Equal("test da", item.Axes.Children[2].Axes.Children![2].Name);
        Assert.All(site.Source.Requests, r => Assert.Equal(("da", "shop", "web"), (r.Language, r.Site, r.Database)));
    }

    /// <summary>A version number belongs to one item, so the others are loaded without it.</summary>
    [Fact]
    public async Task LoadedLater_HasNoVersion()
    {
        var site = new Site("test");

        var item = await site.Facade.GetItemAsync<SampleItem>(new ItemRequest("home") { Version = 3 });
        Assert.NotNull(item!.Axes.Children);
        Assert.NotNull(item.Axes.Parent!.Axes.Parent);

        Assert.Equal(3, site.Source.Requests.First().Version);
        Assert.All(site.Source.Requests.Skip(1), request => Assert.Null(request.Version));
    }

    /// <summary>Other threads can read an item as soon as it is in the cache, so it needs its loader before that.</summary>
    [Fact]
    public async Task Items_HaveTheirLoaderBeforeTheyAreStored()
    {
        var site = new Site("test");
        var stored = new ConcurrentQueue<bool>();
        site.Store.OnSet = value => stored.Enqueue(value is Item { Loader: not null });

        await site.Facade.GetItemByPathAsync<SampleItem>("home");
        await site.Facade.GetItemsByPathsAsync<SampleItem>(["other"]);
        Assert.NotNull(site.FallbackLoader.LoadItem("third"));

        Assert.NotEmpty(stored);
        Assert.All(stored, Assert.True);
    }

    /// <summary>An item that a project stored in the cache itself gets a loader when the facade returns it.</summary>
    [Fact]
    public async Task ItemStoredByTheProject_GetsALoader()
    {
        var site = new Site("test");
        await site.Cache.GetOrCreateAsync("home", () => Task.FromResult<IItem?>(
            BuildItem("home", "stored", BuildItem("home-P", "stored parent", null))));

        var item = await site.Facade.GetItemByPathAsync<SampleItem>("home");

        Assert.Equal("stored parent", item!.Axes.Parent!.Name);
        Assert.Equal("test en", item.Axes.Parent.Axes.Parent?.Name);
    }

    /// <summary>Errors of the item's loader reach the sink of the facade.</summary>
    [Fact]
    public async Task Children_Fail_IsReportedToTheSinkOfTheFacade()
    {
        var site = new Site("test");
        var item = await site.Facade.GetItemByPathAsync<SampleItem>("home");
        site.Source.FailsForChildren = true;

        Assert.Null(item!.Axes.Children);

        Assert.Contains("/sitecore/home", Assert.Single(site.Events).Message);
    }

    /// <summary>The loader asks a service without item requests by ID, also when the ID is not a GUID.</summary>
    [Fact]
    public async Task CustomService_IsAskedById()
    {
        var service = new OldService();
        var options = Options.Create(new AxlisOptions());
        var cache = new SitecoreItemCacheManager(new InMemoryCacheService(), options);
        var item = await new SitecoreFacade(service, cache, options).GetItemFlatAsync<SampleItem>("/home");

        Assert.Equal("parent by id", item!.Axes.Parent?.Name);
        Assert.Equal("parent by id", new SitecoreItemLazyLoader(service, cache).LoadItem("not-a-guid")?.Parent?.Name);
    }

    private static Item BuildItem(string id, string name, Item? parent, List<Item>? children = null)
        => new(id, $"/sitecore/{id}", name, null, 1, true, null, parent, null, children);

    private sealed class SampleItem : ExtendedItem { }

    private sealed class Site : IAxlisDiagnosticsSink
    {
        public Site(string name)
        {
            Source = new TreeSource(name);
            var options = Options.Create(new AxlisOptions());
            Cache = new SitecoreItemCacheManager(Store, options);
            Facade = new SitecoreFacade(Source, Cache, options, this);
            FallbackLoader = new SitecoreItemLazyLoader(Source, Cache);
        }

        public InMemoryCacheService Store { get; } = new();

        public SitecoreItemCacheManager Cache { get; }

        public TreeSource Source { get; }

        public SitecoreFacade Facade { get; }

        public SitecoreItemLazyLoader FallbackLoader { get; }

        public ConcurrentQueue<AxlisDiagnosticEvent> Events { get; } = new();

        public void OnEvent(AxlisDiagnosticEvent evt) => Events.Enqueue(evt);
    }

    /// <summary>
    /// An endless tree. A full item comes with its parent and the first of three children, a flat one with neither.
    /// Items are named after the source and the language.
    /// </summary>
    private sealed class TreeSource(string name) : IItemSource, ISitecoreService
    {
        public string CurrentLanguage { get; set; } = "en";

        public bool FailsForChildren { get; set; }

        public ConcurrentQueue<ItemRequest> Requests { get; } = new();

        public string Name { get; } = name;

        public ItemSourceCapabilities Capabilities => (ItemSourceCapabilities)15;

        public ItemRequest Resolve(ItemRequest request) => new(request.IdOrPath)
        {
            Language = request.Language ?? CurrentLanguage,
            Site = request.Site,
            Database = request.Database,
            Version = request.Version,
            Shape = request.Shape
        };

        public Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
        {
            Requests.Enqueue(request);
            if (request.Shape == ItemShape.Flat)
            {
                return Task.FromResult<IItem?>(Build(request.IdOrPath, request, null));
            }

            var item = Build(request.IdOrPath, request, Build($"{request.IdOrPath}-P", request, null));
            item.SetChildrenData([Build("C0", request, item)], 3, "1");
            return Task.FromResult<IItem?>(item);
        }

        public async Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default)
            => await Task.WhenAll(requests.Select(request => GetItemAsync(request, ct)));

        public Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default)
        {
            Requests.Enqueue(parent);
            return FailsForChildren
                ? throw new HttpRequestException("Unavailable")
                : Task.FromResult<ItemChildrenPage?>(new ItemChildrenPage(
                    [Build($"C{after}", parent, null)], hasNext: after == "1", endCursor: "2"));
        }

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => throw new NotSupportedException();

        private Item Build(string id, ItemRequest request, Item? parent) => BuildItem(id, $"{Name} {request.Language}", parent);
    }

    /// <summary>A service from before item sources, with IDs that are not GUIDs.</summary>
    private sealed class OldService : ISitecoreService
    {
        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default)
            => Task.FromResult<IItem?>(BuildItem("not-a-guid", "home", null));

        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default)
            => Task.FromResult<IItem?>(BuildItem(id, "home", BuildItem("P", "parent by id", null)));

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
