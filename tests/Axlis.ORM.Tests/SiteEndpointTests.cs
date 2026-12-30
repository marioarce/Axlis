using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Extensions;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Services;
using Axlis.ORM.Site;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;

namespace Axlis.ORM.Tests;

/// <summary>Tests for sites with their own GraphQL endpoint, with the registrations that an application uses.</summary>
public sealed class SiteEndpointTests : IDisposable
{
    private const string Path = "/sitecore/content/home";

    private readonly FakeEndpoints _endpoints = new();
    private readonly InMemoryCacheService _store = new();
    private readonly CurrentSite _current = new();
    private ServiceProvider? _provider;

    /// <inheritdoc/>
    public void Dispose()
    {
        _provider?.Dispose();
        _endpoints.Dispose();
    }

    /// <summary>Each site has its own endpoint, and its own API key if there is one. Letter case makes no difference.</summary>
    [Theory]
    [InlineData("shop", "shop.example.com", "shop-key")]
    [InlineData(" SHOP ", "shop.example.com", "shop-key")]
    [InlineData("news", "news.example.com", "default-key")]
    [InlineData("other", "default.example.com", "default-key")]
    [InlineData("", "default.example.com", "default-key")]
    [InlineData(null, "default.example.com", "default-key")]
    public async Task Request_UsesTheEndpointOfItsSite(string? site, string host, string apiKey)
    {
        var item = await Build().GetItemAsync<SampleItem>(new ItemRequest(Path) { Site = site });

        Assert.Equal(host, item?.Name);
        Assert.Equal((host, apiKey), Assert.Single(_endpoints.Requests));
    }

    /// <summary>A request without a site gets the current one, first from the resolver and then from the context.</summary>
    [Theory]
    [InlineData("shop", "news", "shop.example.com")]
    [InlineData(null, "news", "news.example.com")]
    [InlineData(null, "", "default.example.com")]
    public async Task CurrentSite_ComesFromTheResolverThenTheContext(string? resolved, string context, string host)
    {
        _current.Name = resolved;
        var facade = Build(services => services
            .AddSingleton<ISiteResolver>(_current)
            .AddSingleton<ISiteContext>(new FixedSite(context)));

        Assert.Equal(host, (await facade.GetItemByPathAsync<SampleItem>(Path))?.Name);
    }

    /// <summary>One of the two site services is enough.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentSite_NeedsOnlyOneService(bool useResolver)
    {
        _current.Name = "shop";
        var facade = Build(services => _ = useResolver
            ? services.AddSingleton<ISiteResolver>(_current)
            : services.AddSingleton<ISiteContext>(new FixedSite("shop")));

        Assert.Equal("shop.example.com", (await facade.GetItemByPathAsync<SampleItem>(Path))?.Name);
    }

    /// <summary>The same path in two sites is two items, in the cache and in one call for several items.</summary>
    [Fact]
    public async Task SamePath_InTwoSites_IsTwoItems()
    {
        var facade = Build();
        ItemRequest[] requests =
        [
            new(Path) { Site = "shop" }, new(Path), new(Path) { Site = "news" }, new(Path) { Site = "SHOP" }
        ];

        var items = await facade.GetItemsAsync<SampleItem>(requests);
        var requestCount = _endpoints.Requests.Count;
        var again = await facade.GetItemAsync<SampleItem>(new ItemRequest(Path) { Site = "news" });

        Assert.Equal(
            ["shop.example.com", "default.example.com", "news.example.com", "shop.example.com"],
            items.Select(item => item?.Name));
        Assert.Equal("news.example.com", again?.Name);
        Assert.Equal(requestCount, _endpoints.Requests.Count);
    }

    /// <summary>A site without its own endpoint shares the cache entries of the default endpoint.</summary>
    [Fact]
    public async Task UnknownSite_SharesTheDefaultCacheEntry()
    {
        var facade = Build();

        await facade.GetItemByPathAsync<SampleItem>(Path);
        await facade.GetItemAsync<SampleItem>(new ItemRequest(Path) { Site = "other" });

        Assert.Single(_endpoints.Requests);
    }

    /// <summary>Children that are loaded later come from the endpoint of the item, also if that is the default one.</summary>
    [Theory]
    [InlineData("shop", "shop.example.com")]
    [InlineData(null, "default.example.com")]
    public async Task LateChildren_ComeFromTheEndpointOfTheItem(string? site, string host)
    {
        _current.Name = site;
        var facade = Build(services => services.AddSingleton<ISiteResolver>(_current));
        var item = await facade.GetItemByPathAsync<SampleItem>(Path);
        _current.Name = "news";

        var children = item!.Axes.Children;

        Assert.Equal(2, children?.Count());
        Assert.Equal(2, _endpoints.Requests.Count);
        Assert.All(_endpoints.Requests, request => Assert.Equal(host, request.Host));
    }

    /// <summary>Removing an item by its path removes it for the current site only.</summary>
    [Fact]
    public async Task Invalidate_RemovesTheItemOfTheCurrentSite()
    {
        var facade = Build(services => services.AddSingleton<ISiteResolver>(_current));
        ItemRequest[] requests = [new(Path) { Site = "shop" }, new(Path) { Site = "news" }];
        await facade.GetItemsAsync<SampleItem>(requests);
        _endpoints.Requests.Clear();
        _current.Name = "shop";

        await _provider!.GetRequiredService<SitecoreItemCacheManager>().InvalidateAsync(Path);
        foreach (var request in requests)
        {
            await facade.GetItemAsync<SampleItem>(request);
        }

        Assert.Equal("shop.example.com", Assert.Single(_endpoints.Requests).Host);
    }

    /// <summary>A mistake in the options is an error with the names, before any request.</summary>
    [Theory]
    [InlineData("Shop", "https://other.example.com", null, "SiteEndpoints has the same site more than once: shop, Shop")]
    [InlineData("events", "/graphql", null, "The endpoint of the site 'events' in SiteEndpoints is not a full web address")]
    [InlineData("events", "https://events.example.com", "sohp", "The site 'sohp' in SiteApiKeys is not in SiteEndpoints")]
    public void WrongOptions_AreAnError(string site, string endpoint, string? keyFor, string message)
    {
        var exception = Assert.Throws<OptionsValidationException>(() => Build(configure: options =>
        {
            options.SiteEndpoints!.Add(site, endpoint);
            if (keyFor != null)
            {
                options.SiteApiKeys!.Add(keyFor, "secret");
            }
        }));

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
        Assert.Empty(_endpoints.Requests);
    }

    /// <summary>An empty key would send the default key to the site. A site that uses it is left out.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void EmptySiteKey_IsAnError(string? key)
    {
        var exception = Assert.Throws<OptionsValidationException>(
            () => Build(configure: options => options.SiteApiKeys!["news"] = key!));

        Assert.Contains("The API key of the site 'news' in SiteApiKeys is empty", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>The log has the headers of each request at trace level, but no API key.</summary>
    [Fact]
    public async Task Log_HasNoApiKeys()
    {
        var log = new LogText();
        var facade = Build(services => services.AddLogging(
            logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(log)));

        await facade.GetItemsAsync<SampleItem>([new(Path), new(Path) { Site = "shop" }]);

        var text = string.Join(Environment.NewLine, log.Lines);
        Assert.Contains(AxlisGraphQLOptions.ApiKeyHeaderName, text, StringComparison.Ordinal);
        Assert.DoesNotContain("default-key", text, StringComparison.Ordinal);
        Assert.DoesNotContain("shop-key", text, StringComparison.Ordinal);
    }

    /// <summary>A site that the options do not have still uses the client that the application registered for it.</summary>
    [Fact]
    public async Task Factory_SiteWithoutEndpoint_UsesItsNamedClient()
    {
        Build(services => services
            .AddHttpClient("Axlis.GraphQL.legacy", client => client.BaseAddress = new Uri("https://legacy.example.com/"))
            .ConfigurePrimaryHttpMessageHandler(() => _endpoints));

        await _provider!.GetRequiredService<Axlis.ORM.Transport.IGraphQLTransportFactory>().Create("legacy")
            .ExecuteAsync<JsonElement>(new() { Query = "{}", Variables = new Dictionary<string, object?>() });

        Assert.Equal(("legacy.example.com", null), Assert.Single(_endpoints.Requests));
    }

    private ISitecoreFacade Build(
        Action<IServiceCollection>? register = null, Action<AxlisGraphQLOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICacheService>(_store);
        services.AddAxlisORM();
        services.AddAxlisORMGraphQL(options =>
        {
            options.Endpoint = "https://default.example.com/graphql";
            options.ApiKey = "default-key";
            options.SiteEndpoints = new()
            {
                ["shop"] = "https://shop.example.com/graphql",
                ["news"] = "https://news.example.com/graphql"
            };
            options.SiteApiKeys = new() { ["Shop"] = "shop-key" };
            configure?.Invoke(options);
        });
        services.AddHttpClient(HttpGraphQLTransportFactory.DefaultClientName).ConfigurePrimaryHttpMessageHandler(() => _endpoints);
        register?.Invoke(services);
        _provider = services.BuildServiceProvider(validateScopes: true);
        return _provider.GetRequiredService<ISitecoreFacade>();
    }

    private sealed class SampleItem : ExtendedItem;

    private sealed class CurrentSite : ISiteResolver
    {
        public string? Name { get; set; }

        public string? Resolve() => Name;
    }

    private sealed class LogText : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }

    private sealed record FixedSite(string SiteKey) : ISiteContext;

    /// <summary>Answers for every host. Items have the name of the host, and two children on two pages.</summary>
    private sealed class FakeEndpoints : HttpMessageHandler
    {
        public ConcurrentQueue<(string Host, string? ApiKey)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;
            Requests.Enqueue((host, request.Headers.TryGetValues(AxlisGraphQLOptions.ApiKeyHeaderName, out var keys)
                ? string.Join(',', keys)
                : null));

            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var variables = body.RootElement.GetProperty("variables");
            var isSecondPage = variables.TryGetProperty("after", out var after) && after.ValueKind == JsonValueKind.String;
            var data = variables.EnumerateObject()
                .Where(variable => variable.Name.StartsWith("path", StringComparison.Ordinal))
                .ToDictionary(
                    variable => $"item{variable.Name[4..]}",
                    variable => CreateItem(host, variable.Value.GetString()!, isSecondPage ? 2 : 1));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { data }), Encoding.UTF8, "application/json")
            };
        }

        private static object CreateItem(string host, string path, int page) => new
        {
            id = "11111111-1111-1111-1111-111111111111",
            name = host,
            path,
            hasChildren = true,
            children = new
            {
                total = 2,
                pageInfo = new { hasNext = page == 1, endCursor = page.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                results = new[] { new { id = $"22222222-2222-2222-2222-22222222222{page}", name = $"Child {page}", path = $"{path}/child {page}" } }
            }
        };
    }
}
