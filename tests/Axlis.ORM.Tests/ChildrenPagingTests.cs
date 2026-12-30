using System.Collections.Concurrent;
using System.Text.Json;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.GraphQL;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.LazyLoader;
using Axlis.ORM.Results;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Abstractions.NoOp;

namespace Axlis.ORM.Tests;

/// <summary>Tests for items with more children than one response returns.</summary>
public sealed class ChildrenPagingTests
{
    private const string RootPath = "/sitecore/content/home";

    /// <summary>All children are returned, whatever their number, with a real cache and without one.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(50, true)]
    [InlineData(50, false)]
    [InlineData(51, true)]
    [InlineData(51, false)]
    [InlineData(80, true)]
    [InlineData(80, false)]
    [InlineData(120, true)]
    [InlineData(120, false)]
    public async Task Children_ReturnsAllChildrenInOrder(int count, bool withCache)
    {
        var site = new Site(count, withCache);

        var children = await site.GetChildrenAsync();

        Assert.Equal(Enumerable.Range(0, count).Select(ChildName), (children ?? []).Select(c => c.Name));
    }

    /// <summary>A flat item has no children, so all of them are loaded on the first use.</summary>
    [Fact]
    public async Task Children_OfFlatItem_ReturnsAllChildren()
    {
        var site = new Site(80, withCache: true);
        var flat = await site.Facade.GetItemFlatAsync<SampleItem>(RootPath);

        Assert.Equal(80, site.ChildrenOf(flat)!.Count);
    }

    /// <summary>The loaded children stay with the cached item, so later requests need no other call.</summary>
    [Fact]
    public async Task Children_OfCachedItem_AreLoadedOnce()
    {
        var site = new Site(80, withCache: true);
        await site.GetChildrenAsync();
        var requests = site.Transport.Requests.Count;

        Assert.Equal(80, (await site.GetChildrenAsync())!.Count);
        Assert.Equal(requests, site.Transport.Requests.Count);
    }

    /// <summary>The remaining children are asked for by cursor. The item is not loaded again.</summary>
    [Fact]
    public async Task Children_LoadsOnlyTheMissingPages()
    {
        var site = new Site(120, withCache: false);

        await site.GetChildrenAsync();

        Assert.Equal(new[] { null, "50", "100" }, site.Transport.Requests);
    }

    /// <summary>Children of later pages have the same parent as the ones of the first page.</summary>
    [Fact]
    public async Task Children_OfLaterPages_HaveTheParent()
    {
        var site = new Site(80, withCache: true);

        var children = await site.GetChildrenAsync();

        Assert.Equal(RootPath, children![79].InnerItem!.Parent?.Path);
    }

    /// <summary>A reader never sees a part of the children while another one loads them.</summary>
    [Fact]
    public async Task Children_ReadByManyThreads_AreAlwaysComplete()
    {
        var site = new Site(120, withCache: true);
        var item = await site.Facade.GetItemByPathAsync<SampleItem>(RootPath);
        using var start = new Barrier(8);

        var counts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                return site.ChildrenOf(item)!.Count;
            },
            TaskCreationOptions.LongRunning)));

        Assert.All(counts, count => Assert.Equal(120, count));
        Assert.Equal(3, site.Transport.Requests.Count);
    }

    /// <summary>
    /// When a page fails, the children are not returned as if they were complete, the failure is reported,
    /// and the next use tries again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Children_SecondPageFails_IsReportedAndRetried(bool withCache)
    {
        var site = new Site(80, withCache);
        site.Transport.FailingCursor = "50";

        Assert.Null(await site.GetChildrenAsync());

        var reported = Assert.Single(site.Events);
        Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
        Assert.Contains(RootPath, reported.Message);

        site.Transport.FailingCursor = null;
        Assert.Equal(80, (await site.GetChildrenAsync())!.Count);
    }

    /// <summary>A total that counts children the source does not return causes no endless loading.</summary>
    [Fact]
    public async Task Children_TotalIsHigherThanReturned_StopsAtTheLastPage()
    {
        var site = new Site(60, withCache: true);
        site.Transport.ExtraTotal = 5;

        Assert.Equal(60, (await site.GetChildrenAsync())!.Count);
        Assert.Equal(60, (await site.GetChildrenAsync())!.Count);

        Assert.Equal(2, site.Transport.Requests.Count);
    }

    /// <summary>A response that says there is more but repeats its cursor is a failure, not an endless loop.</summary>
    [Fact]
    public async Task Children_CursorDoesNotMove_IsReported()
    {
        var site = new Site(80, withCache: true);
        site.Transport.StuckCursor = "50";

        Assert.Null(await site.GetChildrenAsync());
        Assert.Single(site.Events);
    }

    private static string ChildName(int index) => $"child{index}";

    private sealed class SampleItem : ExtendedItem { }

    /// <summary>The real facade, service, cache manager and lazy loader over a simulated endpoint.</summary>
    private sealed class Site : IAxlisDiagnosticsSink
    {
        private readonly SitecoreItemLazyLoader _loader;

        public Site(int childCount, bool withCache)
        {
            Transport = new PagingTransport(childCount);
            var options = Options.Create(new AxlisOptions());
            var service = new SitecoreService(Transport, Options.Create(new AxlisGraphQLOptions()));
            ICacheService store = withCache
                ? new InMemoryCacheService()
                : new NoOpCacheService(NullLogger<NoOpCacheService>.Instance);
            var cache = new SitecoreItemCacheManager(store, options);
            Facade = new SitecoreFacade(service, cache, options);
            _loader = new SitecoreItemLazyLoader(service, cache, options, this);
        }

        public PagingTransport Transport { get; }

        public SitecoreFacade Facade { get; }

        public ConcurrentQueue<AxlisDiagnosticEvent> Events { get; } = new();

        public void OnEvent(AxlisDiagnosticEvent evt) => Events.Enqueue(evt);

        public async Task<IReadOnlyList<IExtendedItem>?> GetChildrenAsync()
            => ChildrenOf(await Facade.GetItemByPathAsync<SampleItem>(RootPath));

        public IReadOnlyList<IExtendedItem>? ChildrenOf(SampleItem? item)
            => new AxesAdapter((Item)((IExtendedItem)item!).InnerItem!, _loader).Children;
    }

    /// <summary>Returns the children in pages of 50, with the position as cursor.</summary>
    private sealed class PagingTransport : IGraphQLTransport, IGraphQLTransportFactory
    {
        private const int PageSize = 50;
        private readonly int _childCount;

        public PagingTransport(int childCount) => _childCount = childCount;

        /// <summary>The cursor of every request.</summary>
        public ConcurrentQueue<string?> Requests { get; } = new();

        public string? FailingCursor { get; set; }

        public string? StuckCursor { get; set; }

        public int ExtraTotal { get; set; }

        public IGraphQLTransport Create(string? siteKey = null) => this;

        public Task<TResponse?> ExecuteAsync<TResponse>(GraphQLTransportRequest request, CancellationToken ct = default)
        {
            var variables = JsonSerializer.SerializeToElement(request.Variables);
            var after = variables.TryGetProperty("after", out var cursor) ? cursor.GetString() : null;
            Requests.Enqueue(after);
            if (after != null && after == FailingCursor)
            {
                throw new HttpRequestException("Unavailable");
            }

            var start = after == null ? 0 : int.Parse(after);
            var end = Math.Min(start + PageSize, _childCount);
            var hasChildren = !request.Query.Contains("GetItemFlat");
            var response = new
            {
                item = new
                {
                    id = "ROOT",
                    name = "home",
                    path = RootPath,
                    version = 1,
                    hasChildren = _childCount > 0,
                    parent = hasChildren ? new { id = "CONTENT", name = "content", path = "/sitecore/content" } : null,
                    children = hasChildren
                        ? new
                        {
                            total = _childCount + ExtraTotal,
                            pageInfo = new
                            {
                                hasNext = end < _childCount || after == StuckCursor && after != null,
                                endCursor = after != null && after == StuckCursor ? after : end.ToString()
                            },
                            results = Enumerable.Range(start, end - start).Select(i => new
                            {
                                id = $"ID{i}",
                                name = ChildName(i),
                                path = $"{RootPath}/{ChildName(i)}",
                                version = 1,
                                hasChildren = false
                            })
                        }
                        : null
                }
            };

            return Task.FromResult(JsonSerializer.SerializeToElement(response).Deserialize<TResponse>());
        }
    }
}
