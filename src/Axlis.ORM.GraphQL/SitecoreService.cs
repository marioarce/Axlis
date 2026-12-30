using System.Text.Json;
using System.Text.Json.Serialization;
using Axlis.ORM.Core;
using Axlis.ORM.Core.GraphQL;
using Axlis.ORM.GraphQL.Models;
using Axlis.ORM.GraphQL.Queries;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Services;
using Axlis.ORM.Site;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL;

/// <summary>
/// Default <see cref="IItemSource"/> and <see cref="ISitecoreService"/> implementation that fetches Sitecore items via the
/// Axlis GraphQL transport layer. Performs no caching; caching is handled by
/// <c>SitecoreItemCacheManager</c> in the <c>Axlis.ORM</c> facade package.
/// </summary>
public sealed class SitecoreService : IItemSource, IBaseTemplateSource, ISitecoreService, ISitecoreChildrenService
{
    private const string Tag = "graphql.service";

    private readonly IGraphQLTransportFactory _transportFactory;
    private readonly int _batchSize;
    private readonly AxlisGraphQLOptions _options;
    private readonly string _language;
    private readonly ISiteResolver? _siteResolver;
    private readonly ISiteContext? _siteContext;
    private readonly ILogger<SitecoreService>? _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = null,
        MaxDepth = 256,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreService"/>.
    /// </summary>
    /// <param name="transportFactory">Factory used to obtain an <see cref="IGraphQLTransport"/> per operation.</param>
    /// <param name="options">GraphQL transport options (endpoint, language, batch size, etc.).</param>
    /// <param name="logger">Optional logger; pass <c>null</c> to disable logging.</param>
    public SitecoreService(
        IGraphQLTransportFactory transportFactory,
        IOptions<AxlisGraphQLOptions> options,
        ILogger<SitecoreService>? logger = null)
    {
        _transportFactory = transportFactory;
        _options = options.Value;
        _batchSize = options.Value.BatchSize > 0
            ? Math.Min(options.Value.BatchSize, ChildPageSizes.MaxItemsPerRequest)
            : AxlisGraphQLOptions.DefaultBatchSize;
        _language = options.Value.Language;
        _logger = logger;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreService"/> that knows the current site.
    /// </summary>
    /// <param name="transportFactory">Factory used to obtain an <see cref="IGraphQLTransport"/> per operation.</param>
    /// <param name="options">GraphQL transport options (endpoint, language, batch size, etc.).</param>
    /// <param name="siteResolver">Gives the site of requests that name none, or <c>null</c>.</param>
    /// <param name="siteContext">Gives the site if <paramref name="siteResolver"/> does not, or <c>null</c>.</param>
    /// <param name="logger">Optional logger; pass <c>null</c> to disable logging.</param>
    public SitecoreService(
        IGraphQLTransportFactory transportFactory,
        IOptions<AxlisGraphQLOptions> options,
        ISiteResolver? siteResolver,
        ISiteContext? siteContext,
        ILogger<SitecoreService>? logger)
        : this(transportFactory, options, logger)
    {
        _siteResolver = siteResolver;
        _siteContext = siteContext;
    }

    /// <inheritdoc/>
    public string Name => "graphql";

    /// <inheritdoc/>
    public ItemSourceCapabilities Capabilities => ItemSourceCapabilities.Language | ItemSourceCapabilities.Site;

    /// <inheritdoc/>
    public ItemRequest Resolve(ItemRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfSet(request.Database, nameof(request.Database));
        ThrowIfSet(request.Version, nameof(request.Version));

        return new ItemRequest(request.IdOrPath)
        {
            Language = string.IsNullOrWhiteSpace(request.Language) ? _language : request.Language.Trim(),
            Site = ResolveSite(request.Site),
            Shape = request.Shape
        };
    }

    /// <inheritdoc/>
    public Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default)
        => GetItemAsync(new ItemRequest(path), ct);

    /// <inheritdoc/>
    public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default)
        => GetItemAsync(new ItemRequest(id), ct);

    /// <inheritdoc/>
    public Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default)
        => GetItemAsync(new ItemRequest(path) { Shape = ItemShape.Flat }, ct);

    /// <inheritdoc/>
    public async Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(
        IEnumerable<string> paths,
        CancellationToken ct = default)
    {
        var requests = (paths ?? Array.Empty<string>()).Select(path => new ItemRequest(path)).ToList();
        var items = await GetItemsAsync(requests, ct).ConfigureAwait(false);

        var result = new Dictionary<string, IItem?>(requests.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < requests.Count; i++)
        {
            result[requests[i].IdOrPath] = items[i];
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<ItemChildrenPage?> GetChildrenPageAsync(
        string idOrPath,
        string? after,
        CancellationToken ct = default)
        => GetChildrenAsync(new ItemRequest(idOrPath), after, ct);

    /// <inheritdoc/>
    public async Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
    {
        var resolved = Resolve(request);
        var path = resolved.IdOrPath;
        _logger?.LogDebug("{Tag}: GetItem [{Path}] [{Site}] [{Language}] [{Shape}]", Tag, path, resolved.Site, resolved.Language, resolved.Shape);

        // Sitecore's item(path:) argument accepts both paths and GUIDs.
        var variables = QueryVariables.ForItem(resolved.Language!, path);
        var transport = CreateTransport(resolved);
        GraphQLItemData? data;
        if (resolved.Shape == ItemShape.Flat)
        {
            var flatRequest = new GraphQLTransportRequest { Query = GetItemFlatQuery.Query, Variables = variables };
            data = (await transport.ExecuteAsync<GetItemFlatResponse>(flatRequest, ct).ConfigureAwait(false))?.Item;
        }
        else
        {
            var fullRequest = new GraphQLTransportRequest
            {
                Query = GetItemByPathQuery.Query,
                Variables = variables.AddPageSizes(ChildPageSizes.Single)
            };
            data = (await transport.ExecuteAsync<GetItemByPathResponse>(fullRequest, ct).ConfigureAwait(false))?.Item;
        }

        var item = ItemConverter.ToItem(data);

        LogItemResult(item, path);
        return item;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<IItem?>> GetItemsAsync(
        IReadOnlyList<ItemRequest> requests,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        var resolved = requests.Select(Resolve).ToList();
        var items = new IItem?[resolved.Count];

        // One query has one site, one language and one shape.
        var batches = Enumerable.Range(0, resolved.Count)
            .GroupBy(index => (resolved[index].Site, Language: resolved[index].Language!.ToLowerInvariant(), resolved[index].Shape))
            .SelectMany(group => group.Chunk(_batchSize))
            .ToList();

        _logger?.LogDebug(
            "{Tag}: GetItems — {Count} item(s) in {BatchCount} batch(es), batch size {BatchSize}",
            Tag, resolved.Count, batches.Count, _batchSize);

        await Task.WhenAll(batches.Select(batch => ExecuteBatchAsync(resolved, batch, items, ct))).ConfigureAwait(false);

        _logger?.LogDebug(
            "{Tag}: GetItems — {Found}/{Total} items found.",
            Tag, items.Count(item => item != null), items.Length);

        return items;
    }

    /// <inheritdoc/>
    public async Task<ItemChildrenPage?> GetChildrenAsync(
        ItemRequest parent,
        string? after,
        CancellationToken ct = default)
    {
        var resolved = Resolve(parent);
        _logger?.LogDebug(
            "{Tag}: GetChildren [{IdOrPath}] [{Site}] [{Language}] after [{Cursor}]",
            Tag, resolved.IdOrPath, resolved.Site, resolved.Language, after);

        var transport = CreateTransport(resolved);
        var variables = QueryVariables.ForItem(resolved.Language!, resolved.IdOrPath).AddPageSizes(ChildPageSizes.Single);
        variables["after"] = after;
        var request = new GraphQLTransportRequest
        {
            Query = GetItemChildrenQuery.Query,
            Variables = variables
        };

        var response = await transport
            .ExecuteAsync<GetItemChildrenResponse>(request, ct)
            .ConfigureAwait(false);

        var children = response?.Item?.Children;
        if (children == null)
        {
            return null;
        }

        var items = (children.Results ?? new List<GraphQLItemData>())
            .Select(ItemConverter.ToItem)
            .OfType<IItem>()
            .ToList();

        return new ItemChildrenPage(items, children.PageInfo?.HasNext ?? false, children.PageInfo?.EndCursor);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<IReadOnlyCollection<string>?>> GetBaseTemplateIdsAsync(
        IReadOnlyList<ItemRequest> items,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        var resolved = items.Select(Resolve).ToList();
        var results = new IReadOnlyCollection<string>?[resolved.Count];
        var batches = Enumerable.Range(0, resolved.Count)
            .GroupBy(index => (resolved[index].Site, Language: resolved[index].Language!.ToLowerInvariant()))
            .SelectMany(group => group.Chunk(BaseTemplatesQuery.MaxItemsPerRequest))
            .ToList();

        _logger?.LogDebug(
            "{Tag}: GetBaseTemplateIds — {Count} item(s) in {BatchCount} batch(es)", Tag, resolved.Count, batches.Count);

        await Task.WhenAll(batches.Select(async indexes =>
        {
            var first = resolved[indexes[0]];
            var request = BaseTemplatesQuery.Build(indexes.Select(index => resolved[index].IdOrPath).ToList(), first.Language!);
            var data = await CreateTransport(first)
                .ExecuteAsync<Dictionary<string, JsonElement>>(request, ct)
                .ConfigureAwait(false);

            for (var i = 0; data != null && i < indexes.Length; i++)
            {
                if (data.TryGetValue($"item{i}", out var item) && item.ValueKind == JsonValueKind.Object)
                {
                    (results[indexes[i]], var isCut) = BaseTemplatesQuery.Read(item);
                    if (isCut)
                    {
                        _logger?.LogWarning(
                            "{Tag}: The template of [{Path}] has base templates over {Levels} levels or more. Deeper ones are not found.",
                            Tag, resolved[indexes[i]].IdOrPath, BaseTemplatesQuery.Levels);
                    }
                }
            }
        })).ConfigureAwait(false);

        return results;
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    /// <summary>
    /// Executes one batch query with GraphQL aliases, and puts the items in <paramref name="items"/>.
    /// </summary>
    /// <param name="requests">All requests, resolved.</param>
    /// <param name="indexes">The positions of the requests in this batch. They have the same site, language and shape.</param>
    /// <param name="items">The results of all requests.</param>
    /// <param name="ct">Cancellation token.</param>
    private async Task ExecuteBatchAsync(
        IReadOnlyList<ItemRequest> requests,
        int[] indexes,
        IItem?[] items,
        CancellationToken ct)
    {
        var first = requests[indexes[0]];
        var paths = indexes.Select(index => requests[index].IdOrPath).ToList();
        var (request, _) = GraphQLQueryBuilder.BuildBatchRequest(paths, first.Language!, first.Shape);
        var transport = CreateTransport(first);

        // The batch query response data is a flat dictionary of alias → raw JSON element.
        var data = await transport
            .ExecuteAsync<Dictionary<string, JsonElement>>(request, ct)
            .ConfigureAwait(false);

        for (var i = 0; data != null && i < indexes.Length; i++)
        {
            if (data.TryGetValue($"item{i}", out var element) && element.ValueKind != JsonValueKind.Null)
            {
                var itemData = JsonSerializer.Deserialize<GraphQLItemData>(element.GetRawText(), _jsonOptions);
                items[indexes[i]] = ItemConverter.ToItem(itemData);
            }
        }
    }

    private IGraphQLTransport CreateTransport(ItemRequest resolved)
        => _transportFactory.Create(string.IsNullOrEmpty(resolved.Site) ? null : resolved.Site);

    /// <summary>
    /// Returns the site as it is written in the options. The result is empty, and not <c>null</c>, for the default
    /// endpoint. Otherwise a request that is resolved again later would get the site that is current then.
    /// </summary>
    private string ResolveSite(string? requested)
    {
        var site = requested ?? _siteResolver?.Resolve() ?? _siteContext?.SiteKey;
        if (string.IsNullOrWhiteSpace(site))
        {
            return string.Empty;
        }

        var name = _options.FindSiteName(site.Trim());
        if (name == null)
        {
            _logger?.LogDebug("{Tag}: The site [{Site}] has no endpoint of its own, using the default one", Tag, site);
        }

        return name ?? string.Empty;
    }

    private void ThrowIfSet(object? value, string feature)
    {
        if (value is not null and not "")
        {
            throw new NotSupportedException($"The {Name} source does not support {feature}.");
        }
    }

    private void LogItemResult(IItem? item, string key)
    {
        if (item == null)
            _logger?.LogDebug("{Tag}: Item not found — [{Key}]", Tag, key);
        else
            _logger?.LogInformation("{Tag}: Item found — [{Key}]", Tag, key);
    }
}
