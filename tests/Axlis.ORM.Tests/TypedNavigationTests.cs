using System.Collections.Concurrent;
using System.Text.Json;
using Axlis.ORM.Attributes;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.GraphQL;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Abstractions.NoOp;

namespace Axlis.ORM.Tests;

/// <summary>Tests for <c>GetChildren</c>, <c>GetDescendants</c> and <c>ClosestParent</c> with a model class.</summary>
public sealed class TypedNavigationTests : IAxlisDiagnosticsSink
{
    private const string BannerId = "{00000000-0000-0000-0000-0000000000B0}";

    private static readonly string Banner = Id(0xB0);

    private readonly Tree _tree = new();
    private readonly List<AxlisDiagnosticEvent> _events = [];
    private readonly LogText _log = new();

    /// <summary>Children of the template and of a template that inherits from it over two levels are returned.</summary>
    [Fact]
    public async Task GetChildren_ReturnsOnlyTheTemplate()
    {
        _tree.Bases = new() { [Id(1)] = [Id(2)], [Id(2)] = [Banner], [Id(3)] = [Id(4)] };
        _tree.Add("/home/exact", Banner);
        _tree.Add("/home/inherits", Id(1));
        _tree.Add("/home/other", Id(3));
        var home = await GetHomeAsync();

        Assert.Equal(["exact", "inherits"], home.Axes.GetChildren<BannerItem>().Select(item => item.Name));
        Assert.Equal(["inherits"], home.Axes.GetChildren<BannerItem>(item => item.Name != "exact").Select(item => item.Name));
        Assert.Equal(3, home.Axes.GetChildren<ExtendedItem>().Count);
        Assert.Equal([true, true, false], home.Axes.Children!.Select(item => item.IsOfTemplate<BannerItem>()));
        Assert.Equal(1, _tree.TemplateRequests);
    }

    /// <summary>Items of other templates are left out, but their children are still looked at.</summary>
    [Fact]
    public async Task GetDescendants_ReturnsOnlyTheTemplate()
    {
        _tree.Add("/home/folder", Id(3));
        _tree.Add("/home/folder/banner", Banner);
        _tree.Add("/home/folder/banner/text", Id(4));
        var home = await GetHomeAsync();

        Assert.Equal(["banner"], home.Axes.GetDescendants<BannerItem>().Select(item => item.Name));
        Assert.Equal(["folder", "banner", "text"], home.Axes.GetDescendants<ExtendedItem>().Select(item => item.Name));
    }

    /// <summary>Parents of other templates are skipped, and so is the item itself.</summary>
    [Fact]
    public async Task ClosestParent_SkipsOtherTemplates()
    {
        _tree.Add("/home/section", Banner);
        _tree.Add("/home/section/folder", Id(3));
        _tree.Add("/home/section/folder/banner", Banner);
        var facade = BuildFacade();

        var banner = await facade.GetItemByPathAsync<ExtendedItem>("/home/section/folder/banner");
        var section = await facade.GetItemByPathAsync<ExtendedItem>("/home/section");

        Assert.Equal("section", banner!.Axes.ClosestParent<BannerItem>()?.Name);
        Assert.Null(section!.Axes.ClosestParent<BannerItem>());
    }

    /// <summary>One small request finds the base templates of 10 templates, and the result is kept.</summary>
    [Fact]
    public async Task BaseTemplates_AreLoadedOnce()
    {
        for (var i = 0; i < 50; i++)
        {
            _tree.Add($"/home/child{i}", Id(100 + (i % 12)));
        }

        var facade = BuildFacade(new InMemoryCacheService());
        var home = await facade.GetItemByPathAsync<ExtendedItem>("/home");

        Assert.Empty(home!.Axes.GetChildren<BannerItem>());
        Assert.Equal(2, _tree.TemplateRequests);

        Assert.Empty(home.Axes.GetChildren<BannerItem>());
        var flat = await facade.GetItemFlatAsync<ExtendedItem>("/home/child7");
        Assert.False(flat.IsOfTemplate<BannerItem>());
        Assert.Equal(2, _tree.TemplateRequests);
    }

    /// <summary>Without a cache, the item still keeps what it knows.</summary>
    [Fact]
    public async Task BaseTemplates_AreKeptWithTheItem()
    {
        _tree.Add("/home/other", Id(3));
        var home = await GetHomeAsync();

        home.Axes.GetChildren<BannerItem>();
        home.Axes.GetChildren<BannerItem>();

        Assert.Equal(1, _tree.TemplateRequests);
    }

    /// <summary>If all children have the template, there is nothing to ask.</summary>
    [Fact]
    public async Task SameTemplate_AsksNothing()
    {
        _tree.Add("/home/a", Banner);
        _tree.Add("/home/b", Banner.ToUpperInvariant());
        var home = await GetHomeAsync();

        Assert.Equal(2, home.Axes.GetChildren<BannerItem>().Count);
        Assert.Equal(0, _tree.TemplateRequests);
    }

    /// <summary>A failed request gives no incomplete result, and is reported. The next call tries again.</summary>
    [Fact]
    public async Task FailedRequest_GivesNothing()
    {
        _tree.Add("/home/exact", Banner);
        _tree.Add("/home/other", Id(3));
        _tree.Add("/home/other/text", Id(4));
        var facade = BuildFacade();
        var home = (await facade.GetItemByPathAsync<ExtendedItem>("/home"))!;
        var text = (await facade.GetItemByPathAsync<ExtendedItem>("/home/other/text"))!;
        _tree.Fails = true;

        Assert.Empty(home.Axes.GetChildren<BannerItem>());
        Assert.Empty(home.Axes.GetDescendants<BannerItem>());
        Assert.Null(text.Axes.ClosestParent<BannerItem>());
        Assert.Equal(3, _events.Count);
        Assert.All(_events, entry => Assert.Equal(DiagnosticSeverity.Error, entry.Severity));
        Assert.Contains("base templates of 1 item(s), such as [/home/other]: No connection.", _events[0].Message, StringComparison.Ordinal);

        _tree.Fails = false;
        Assert.Single(home.Axes.GetChildren<BannerItem>());
    }

    /// <summary>A name in the attribute cannot be compared with an ID, so there is nothing to ask.</summary>
    [Fact]
    public async Task ClassWithTemplateName_AsksNothing()
    {
        _tree.Add("/home/other", Id(3));
        var home = await GetHomeAsync();
        _tree.Fails = true;

        Assert.Single(home.Axes.GetChildren<NamedItem>());
        Assert.Single(home.Axes.GetDescendants<NamedItem>());
        Assert.True(home.IsOfTemplate<NamedItem>());
        Assert.Equal(0, _tree.TemplateRequests);
        Assert.Empty(_events);
    }

    /// <summary>If the item that was asked for is gone, another item of the template can tell.</summary>
    [Fact]
    public async Task DeletedItem_IsReplacedByAnother()
    {
        _tree.Bases = new() { [Id(1)] = [Banner] };
        _tree.Add("/home/gone", Id(1));
        _tree.Add("/home/here", Id(1));
        _tree.Add("/home/alone", Id(3));
        var home = await GetHomeAsync();
        _tree.Remove("/home/gone");
        _tree.Remove("/home/alone");

        Assert.Equal(["gone", "here"], home.Axes.GetChildren<BannerItem>().Select(item => item.Name));
        Assert.Empty(_events);
    }

    /// <summary>Only the first levels are asked for. The log says so if there may be more.</summary>
    [Theory]
    [InlineData(5, true, false)]
    [InlineData(6, true, true)]
    [InlineData(7, false, true)]
    public async Task DeepTemplates_AreReported(int depth, bool isFound, bool isReported)
    {
        _tree.Bases = Enumerable.Range(1, depth).ToDictionary(level => Id(level), level => new[] { level == depth ? Banner : Id(level + 1) });
        _tree.Add("/home/deep", Id(1));

        var home = await GetHomeAsync();

        Assert.Equal(isFound ? 1 : 0, home.Axes.GetChildren<BannerItem>().Count);
        Assert.Equal(isReported, _log.Warnings.Any(line => line.Contains("base templates over 6 levels", StringComparison.Ordinal)));
    }

    /// <summary>A service that knows no base templates gives the same items as before, with one warning.</summary>
    [Fact]
    public async Task CustomService_AcceptsEveryItem()
    {
        _tree.Add("/home/exact", Banner);
        _tree.Add("/home/other", Id(3));
        var home = (await BuildFacade(service: new CustomService(BuildService())).GetItemByPathAsync<ExtendedItem>("/home"))!;

        Assert.Equal(2, home.Axes.GetChildren<BannerItem>().Count);
        Assert.Equal(2, home.Axes.GetDescendants<BannerItem>().Count);
        Assert.Single(_log.Warnings, line => line.Contains(nameof(IBaseTemplateSource), StringComparison.Ordinal));
        Assert.Empty(_events);
    }

    /// <inheritdoc/>
    void IAxlisDiagnosticsSink.OnEvent(AxlisDiagnosticEvent diagnosticEvent) => _events.Add(diagnosticEvent);

    private static string Id(int number) => new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)number).ToString();

    private async Task<ExtendedItem> GetHomeAsync() => (await BuildFacade().GetItemByPathAsync<ExtendedItem>("/home"))!;

    private SitecoreService BuildService() => new(_tree, Options.Create(new AxlisGraphQLOptions()), new Logger<SitecoreService>(_log));

    private SitecoreFacade BuildFacade(ICacheService? store = null, ISitecoreService? service = null)
    {
        var options = Options.Create(new AxlisOptions { EnableDiagnostics = true });
        var cache = new SitecoreItemCacheManager(store ?? new NoOpCacheService(new Logger<NoOpCacheService>(_log)), options);
        return new SitecoreFacade(service ?? BuildService(), cache, options, this, new Logger<SitecoreFacade>(_log));
    }

    [SitecoreTemplate(BannerId)]
    private sealed class BannerItem : ExtendedItem;

    [SitecoreTemplate("Sample Page")]
    private sealed class NamedItem : ExtendedItem;

    private sealed class LogText : ILoggerFactory, ILogger
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Warnings.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A service of a project, from before item sources existed.</summary>
    private sealed class CustomService(ISitecoreService inner) : ISitecoreService
    {
        public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default) => inner.GetItemByPathAsync(path, ct);

        public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default) => inner.GetItemByIdAsync(id, ct);

        public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default) => inner.GetItemFlatAsync(path, ct);

        public Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(IEnumerable<string> paths, CancellationToken ct = default)
            => inner.GetItemsByPathsAsync(paths, ct);
    }

    /// <summary>Answers the queries from a small tree. The ID of an item is its path.</summary>
    private sealed class Tree : IGraphQLTransport, IGraphQLTransportFactory
    {
        private readonly List<(string Path, string TemplateId)> _items = [("/home", Id(200))];

        public Dictionary<string, string[]> Bases { get; set; } = [];

        public bool Fails { get; set; }

        public int TemplateRequests { get; private set; }

        public void Add(string path, string templateId) => _items.Add((path, templateId));

        public void Remove(string path) => _items.RemoveAll(item => item.Path == path);

        public IGraphQLTransport Create(string? siteKey = null) => this;

        public Task<TResponse?> ExecuteAsync<TResponse>(GraphQLTransportRequest request, CancellationToken ct = default)
        {
            var isForTemplates = request.Query.Contains("query GetBaseTemplates(", StringComparison.Ordinal);
            TemplateRequests += isForTemplates ? 1 : 0;
            if (isForTemplates && Fails)
            {
                throw new InvalidOperationException("No connection.");
            }

            var variables = JsonSerializer.SerializeToElement(request.Variables);
            var levels = request.Query.Split("baseTemplates").Length - 1;
            var paths = variables.EnumerateObject().Where(variable => variable.Name.StartsWith("path", StringComparison.Ordinal)).ToList();
            var data = paths.ToDictionary(
                path => $"item{path.Name[4..]}",
                path => _items.Exists(item => item.Path == path.Value.GetString())
                    ? isForTemplates
                        ? new { template = WriteTemplate(FindTemplate(path.Value.GetString()!), levels / paths.Count) }
                        : Write(path.Value.GetString()!, isTop: true)
                    : null);
            return Task.FromResult(JsonSerializer.SerializeToElement(data)
                .Deserialize<TResponse>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
        }

        private string FindTemplate(string path) => _items.Find(item => item.Path == path).TemplateId;

        private object WriteTemplate(string id, int levels) => levels == 0
            ? new { id }
            : new { id, baseTemplates = Bases.GetValueOrDefault(id, []).Select(baseId => WriteTemplate(baseId, levels - 1)) };

        private object Write(string path, bool isTop)
        {
            var parent = path[..path.LastIndexOf('/')];
            var children = _items.Where(item => item.Path[..item.Path.LastIndexOf('/')] == path).ToList();
            return new
            {
                id = path,
                path,
                name = path[(path.LastIndexOf('/') + 1)..],
                hasChildren = children.Count > 0,
                template = new { id = FindTemplate(path), name = "Test" },
                parent = isTop && parent.Length > 0 ? Write(parent, isTop: false) : null,
                children = isTop
                    ? new { total = children.Count, pageInfo = new { hasNext = false }, results = children.Select(child => Write(child.Path, isTop: false)) }
                    : null
            };
        }
    }
}
