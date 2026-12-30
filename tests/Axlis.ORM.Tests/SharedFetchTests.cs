using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Abstractions.NoOp;

namespace Axlis.ORM.Tests;

/// <summary>Tests for callers that ask for the same item at the same time.</summary>
public sealed class SharedFetchTests
{
    private const string Path = "/sitecore/content/home";
    private const string Id = "110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9";
    private const int Callers = 20;
    private const int TimeoutMs = 10_000;

    private readonly GatedFetch _fetch = new();
    private readonly SitecoreItemCacheManager _cache = BuildManager(new InMemoryCacheService());

    /// <summary>Simultaneous callers share one fetch, with a real cache and with the no-op one.</summary>
    [Theory(Timeout = TimeoutMs)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimultaneousCallers_MakeOneFetch(bool withCache)
    {
        var cache = withCache ? _cache : BuildManager(new NoOpCacheService(NullLogger<NoOpCacheService>.Instance));
        var calls = StartCallers(cache);

        _fetch.Complete(BuildItem());
        var items = await Task.WhenAll(calls);

        Assert.Equal(1, _fetch.Count);
        Assert.All(items, item => Assert.Equal(Path, item?.Path));
    }

    /// <summary>A caller that cancels stops waiting at once. The others still get the item.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task FirstCallerCancels_OthersGetTheItem()
    {
        using var source = new CancellationTokenSource();
        var cancelled = _cache.GetOrCreateAsync(Path, _fetch.RunAsync, source.Token);
        var others = StartCallers(_cache, Callers - 1);

        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        _fetch.Complete(BuildItem());
        var items = await Task.WhenAll(others);

        Assert.Equal(1, _fetch.Count);
        Assert.All(items, Assert.NotNull);
    }

    /// <summary>The facade does not hand the token of one caller to the fetch that others share.</summary>
    [Theory(Timeout = TimeoutMs)]
    [InlineData("path")]
    [InlineData("id")]
    [InlineData("flat")]
    [InlineData("path result")]
    [InlineData("id result")]
    [InlineData("flat result")]
    public async Task FacadeCallerCancels_OthersGetTheItem(string method)
    {
        var facade = new SitecoreFacade(new GatedSitecoreService(_fetch), _cache, Options.Create(new AxlisOptions()));
        using var source = new CancellationTokenSource();
        var cancelled = CallFacadeAsync(facade, method, source.Token);
        var other = CallFacadeAsync(facade, method, CancellationToken.None);

        source.Cancel();
        Assert.Null(await cancelled);
        _fetch.Complete(BuildItem());

        Assert.NotNull(await other);
        Assert.Equal(1, _fetch.Count);
    }

    /// <summary>A failure reaches every waiting caller, and the next call tries again.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task FetchFails_EveryCallerFails_NextCallRetries()
    {
        var calls = StartCallers(_cache);

        _fetch.Fail(new InvalidOperationException("Unavailable"));

        foreach (var call in calls)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => call);
        }

        Assert.Equal(1, _fetch.Count);
        Assert.NotNull(await _cache.GetOrCreateAsync(Path, () => Task.FromResult<IItem?>(BuildItem())));
    }

    /// <summary>A factory that throws before it returns a task is handled like any other failure.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task FactoryThrowsDirectly_NextCallRetries()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _cache.GetOrCreateAsync(Path, () => throw new InvalidOperationException("Unavailable")));

        Assert.NotNull(await _cache.GetOrCreateAsync(Path, () => Task.FromResult<IItem?>(BuildItem())));
    }

    /// <summary>Waiting callers share the answer that an item is missing. The next call asks again.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task MissingItem_IsSharedButNotCached()
    {
        var calls = StartCallers(_cache);

        _fetch.Complete(null);
        var items = await Task.WhenAll(calls);

        Assert.Equal(1, _fetch.Count);
        Assert.All(items, Assert.Null);
        Assert.NotNull(await _cache.GetOrCreateAsync(Path, () => Task.FromResult<IItem?>(BuildItem())));
    }

    /// <summary>A fetch that started before an invalidation may hold old content, so it is not reused.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task InvalidateDuringFetch_LaterCallersFetchAgain()
    {
        var early = _cache.GetOrCreateAsync(Path, _fetch.RunAsync);
        await _cache.InvalidateAsync(Path);

        var published = BuildItem();
        var later = await _cache.GetOrCreateAsync(Path, () => Task.FromResult<IItem?>(published));
        var old = BuildItem();
        _fetch.Complete(old);

        Assert.Same(old, await early);
        Assert.Same(published, later);
        Assert.Same(published, await _cache.GetOrCreateAsync(Path, _fetch.RunAsync));
    }

    /// <summary>The content of a fetch from before an invalidation is not stored by ID or by path.</summary>
    [Theory(Timeout = TimeoutMs)]
    [InlineData(Id)]
    [InlineData(Path)]
    public async Task InvalidateDuringFetch_OldContentIsNotStored(string idOrPath)
    {
        var early = _cache.GetOrCreateAsync(Path, _fetch.RunAsync);
        await _cache.InvalidateAsync(Path);
        _fetch.Complete(BuildItem());
        await early;

        var published = BuildItem();

        Assert.Same(published, await _cache.GetOrCreateAsync(idOrPath, () => Task.FromResult<IItem?>(published)));
    }

    /// <summary>When a fetch from before an invalidation ends, callers can still join the newer one.</summary>
    [Fact(Timeout = TimeoutMs)]
    public async Task OldFetchEnds_NewerFetchIsStillShared()
    {
        var early = _cache.GetOrCreateAsync(Path, _fetch.RunAsync);
        await _cache.InvalidateAsync(Path);
        var newer = new GatedFetch();
        var second = _cache.GetOrCreateAsync(Path, newer.RunAsync);
        _fetch.Complete(BuildItem());
        await early;

        var third = _cache.GetOrCreateAsync(Path, newer.RunAsync);
        newer.Complete(BuildItem());

        Assert.Same(await second, await third);
        Assert.Equal(1, newer.Count);
    }

    private static SitecoreItemCacheManager BuildManager(ICacheService cache)
        => new(cache, Options.Create(new AxlisOptions()));

    private static Item BuildItem()
        => new(Id, Path, "home", null, 1, false, null, null, null, null);

    private static async Task<SampleItem?> CallFacadeAsync(SitecoreFacade facade, string method, CancellationToken ct)
        => method switch
        {
            "path" => await facade.GetItemByPathAsync<SampleItem>(Path, ct),
            "id" => await facade.GetItemByIdAsync<SampleItem>(Path, ct),
            "flat" => await facade.GetItemFlatAsync<SampleItem>(Path, ct),
            "path result" => (await facade.GetItemByPathWithResultAsync<SampleItem>(Path, ct)).Value,
            "id result" => (await facade.GetItemByIdWithResultAsync<SampleItem>(Path, ct)).Value,
            "flat result" => (await facade.GetItemFlatWithResultAsync<SampleItem>(Path, ct)).Value,
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };

    private List<Task<IItem?>> StartCallers(SitecoreItemCacheManager cache, int count = Callers)
        => Enumerable.Range(0, count).Select(_ => cache.GetOrCreateAsync(Path, _fetch.RunAsync)).ToList();

    private sealed class SampleItem : ExtendedItem { }

    /// <summary>A fetch that ends only when the test says so.</summary>
    private sealed class GatedFetch
    {
        private readonly TaskCompletionSource<IItem?> _source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _count;

        public int Count => _count;

        public Task<IItem?> RunAsync() => RunAsync(CancellationToken.None);

        public Task<IItem?> RunAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _count);
            return _source.Task.WaitAsync(ct);
        }

        public void Complete(IItem? item) => _source.SetResult(item);

        public void Fail(Exception error) => _source.SetException(error);
    }

    private sealed class GatedSitecoreService : ISitecoreService
    {
        private readonly GatedFetch _fetch;

        public GatedSitecoreService(GatedFetch fetch) => _fetch = fetch;

        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default) => _fetch.RunAsync(ct);

        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default) => _fetch.RunAsync(ct);

        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default) => _fetch.RunAsync(ct);

        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
