using System.Text.Json;
using System.Text.Json.Serialization;
using Axlis.ORM.Core;
using Axlis.ORM.Core.GraphQL;
using Axlis.ORM.GraphQL.Models;
using Axlis.ORM.GraphQL.Queries;
using Axlis.ORM.GraphQL.Transport;
using Axlis.ORM.Services;
using Axlis.ORM.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL;

/// <summary>
/// Default <see cref="ISitecoreService"/> implementation that fetches Sitecore items via the
/// Axlis GraphQL transport layer. Performs no caching; caching is handled by
/// <c>SitecoreItemCacheManager</c> in the <c>Axlis.ORM</c> facade package.
/// </summary>
public sealed class SitecoreService : ISitecoreService, ISitecoreChildrenService
{
    private const string Tag = "graphql.service";

    private readonly IGraphQLTransportFactory _transportFactory;
    private readonly int _batchSize;
    private readonly string _language;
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
        _batchSize = options.Value.BatchSize > 0
            ? Math.Min(options.Value.BatchSize, ChildPageSizes.MaxItemsPerRequest)
            : AxlisGraphQLOptions.DefaultBatchSize;
        _language = options.Value.Language;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IItem?> GetItemByPathAsync(string path, CancellationToken ct = default)
    {
        _logger?.LogDebug("{Tag}: GetItemByPath [{Path}]", Tag, path);

        var transport = _transportFactory.Create();
        var request = new GraphQLTransportRequest
        {
            Query = GetItemByPathQuery.Query,
            Variables = QueryVariables.ForItem(_language, path).AddPageSizes(ChildPageSizes.Single)
        };

        var response = await transport
            .ExecuteAsync<GetItemByPathResponse>(request, ct)
            .ConfigureAwait(false);

        var item = ItemConverter.ToItem(response?.Item);

        LogItemResult(item, path);
        return item;
    }

    /// <inheritdoc/>
    public async Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct = default)
    {
        _logger?.LogDebug("{Tag}: GetItemById [{Id}]", Tag, id);

        var transport = _transportFactory.Create();

        // Sitecore's item(path:) argument accepts both paths and GUIDs.
        var request = new GraphQLTransportRequest
        {
            Query = GetItemByPathQuery.Query,
            Variables = QueryVariables.ForItem(_language, id).AddPageSizes(ChildPageSizes.Single)
        };

        var response = await transport
            .ExecuteAsync<GetItemByPathResponse>(request, ct)
            .ConfigureAwait(false);

        var item = ItemConverter.ToItem(response?.Item);

        LogItemResult(item, id);
        return item;
    }

    /// <inheritdoc/>
    public async Task<IDictionary<string, IItem?>> GetItemsByPathsAsync(
        IEnumerable<string> paths,
        CancellationToken ct = default)
    {
        var pathList = paths?.ToList() ?? new List<string>();
        var result = new Dictionary<string, IItem?>(pathList.Count, StringComparer.OrdinalIgnoreCase);

        if (pathList.Count == 0)
        {
            return result;
        }

        _logger?.LogDebug(
            "{Tag}: GetItemsByPaths — {Count} path(s), batch size {BatchSize}",
            Tag, pathList.Count, _batchSize);

        // Chunk paths and process each batch, preserving order in the result dict.
        var batches = ChunkList(pathList, _batchSize);
        var batchCount = batches.Count;

        var batchTasks = batches.Select((batch, index) =>
            ExecuteBatchAsync(batch, index, batchCount, ct));

        var batchResults = await Task.WhenAll(batchTasks).ConfigureAwait(false);

        foreach (var batchResult in batchResults)
        {
            foreach (var (path, item) in batchResult)
            {
                result[path] = item;
            }
        }

        _logger?.LogDebug(
            "{Tag}: GetItemsByPaths — {Found}/{Total} items found.",
            Tag, result.Count(r => r.Value != null), pathList.Count);

        return result;
    }

    /// <inheritdoc/>
    public async Task<IItem?> GetItemFlatAsync(string path, CancellationToken ct = default)
    {
        _logger?.LogDebug("{Tag}: GetItemFlat [{Path}]", Tag, path);

        var transport = _transportFactory.Create();
        var request = new GraphQLTransportRequest
        {
            Query = GetItemFlatQuery.Query,
            Variables = QueryVariables.ForItem(_language, path)
        };

        var response = await transport
            .ExecuteAsync<GetItemFlatResponse>(request, ct)
            .ConfigureAwait(false);

        var item = ItemConverter.ToItem(response?.Item);

        LogItemResult(item, path);
        return item;
    }

    /// <inheritdoc/>
    public async Task<ItemChildrenPage?> GetChildrenPageAsync(
        string idOrPath,
        string? after,
        CancellationToken ct = default)
    {
        _logger?.LogDebug("{Tag}: GetChildrenPage [{IdOrPath}] after [{Cursor}]", Tag, idOrPath, after);

        var transport = _transportFactory.Create();
        var variables = QueryVariables.ForItem(_language, idOrPath).AddPageSizes(ChildPageSizes.Single);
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

    // ── Private helpers ──────────────────────────────────────────────────────

    /// <summary>
    /// Executes a single batch query for a subset of paths using GraphQL aliases.
    /// </summary>
    private async Task<Dictionary<string, IItem?>> ExecuteBatchAsync(
        List<string> paths,
        int batchIndex,
        int totalBatches,
        CancellationToken ct)
    {
        var result = new Dictionary<string, IItem?>(paths.Count, StringComparer.OrdinalIgnoreCase);

        _logger?.LogDebug(
            "{Tag}: Batch [{Current}/{Total}] — {Count} item(s).",
            Tag, batchIndex + 1, totalBatches, paths.Count);

        var (request, aliasToPath) = GraphQLQueryBuilder.BuildBatchRequest(paths, _language);
        var transport = _transportFactory.Create();

        // The batch query response data is a flat dictionary of alias → raw JSON element.
        var data = await transport
            .ExecuteAsync<Dictionary<string, JsonElement>>(request, ct)
            .ConfigureAwait(false);

        if (data == null)
        {
            foreach (var path in paths) result[path] = null;
            return result;
        }

        foreach (var (alias, path) in aliasToPath)
        {
            if (data.TryGetValue(alias, out var element) &&
                element.ValueKind != JsonValueKind.Null)
            {
                var itemData = JsonSerializer.Deserialize<GraphQLItemData>(
                    element.GetRawText(), _jsonOptions);

                result[path] = ItemConverter.ToItem(itemData);
            }
            else
            {
                result[path] = null;
            }
        }

        return result;
    }

    private void LogItemResult(IItem? item, string key)
    {
        if (item == null)
            _logger?.LogDebug("{Tag}: Item not found — [{Key}]", Tag, key);
        else
            _logger?.LogInformation("{Tag}: Item found — [{Key}]", Tag, key);
    }

    private static List<List<T>> ChunkList<T>(List<T> source, int chunkSize)
    {
        var chunks = new List<List<T>>();
        for (var i = 0; i < source.Count; i += chunkSize)
        {
            chunks.Add(source.GetRange(i, Math.Min(chunkSize, source.Count - i)));
        }
        return chunks;
    }
}
