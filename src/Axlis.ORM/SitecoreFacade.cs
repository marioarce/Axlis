using Axlis.ORM.Caching;
using Axlis.ORM.LazyLoader;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM;

/// <summary>
/// Default <see cref="ISitecoreFacade"/> implementation.
/// Provides two API flavors:
/// <list type="bullet">
///   <item><description><b>Clean</b> — <c>Get*Async&lt;T&gt;</c> returns <c>T?</c>; errors are logged internally.</description></item>
///   <item><description><b>Rich</b> — <c>Get*WithResultAsync&lt;T&gt;</c> returns <see cref="AxlisResult{T}"/> with item, metadata, and diagnostics.</description></item>
/// </list>
/// Caching is handled by <see cref="SitecoreItemCacheManager"/>; the underlying data access
/// is delegated to an <see cref="IItemSource"/>, or to an <see cref="ISitecoreService"/> that is not one.
/// </summary>
public sealed class SitecoreFacade : ISitecoreFacade
{
    private const string Tag = "axlis.facade";

    private readonly ItemFetcher _fetcher;
    private readonly IAxlisDiagnosticsSink? _diagnosticsSink;
    private readonly bool _diagnosticsEnabled;
    private readonly ILogger<SitecoreFacade>? _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreFacade"/>.
    /// </summary>
    public SitecoreFacade(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        IOptions<AxlisOptions> options,
        IAxlisDiagnosticsSink? diagnosticsSink = null,
        ILogger<SitecoreFacade>? logger = null)
    {
        _diagnosticsSink = diagnosticsSink;
        _diagnosticsEnabled = options.Value.EnableDiagnostics;
        _logger = logger;
        _fetcher = new ItemFetcher(sitecoreService, cacheManager, _diagnosticsEnabled ? diagnosticsSink : null, logger);
    }

    // ── Clean API ─────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<T?> GetItemByPathAsync<T>(string path, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetAsync<T>(path, ItemShape.Full, byId: false, ct);

    /// <inheritdoc/>
    public Task<T?> GetItemByIdAsync<T>(string id, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetAsync<T>(id, ItemShape.Full, byId: true, ct);

    /// <inheritdoc/>
    public Task<IEnumerable<T?>> GetItemsByPathsAsync<T>(IEnumerable<string> paths, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetItemsAsync<T>(ToRequests(paths), ct);

    /// <inheritdoc/>
    public Task<T?> GetItemFlatAsync<T>(string path, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetAsync<T>(path, ItemShape.Flat, byId: false, ct);

    /// <inheritdoc/>
    public async Task<T?> GetItemAsync<T>(ItemRequest request, CancellationToken ct = default)
        where T : class, IBaseItem
        => LogError(await FetchAsync<T>(request, byId: false, ct).ConfigureAwait(false), request.IdOrPath);

    /// <inheritdoc/>
    public async Task<IEnumerable<T?>> GetItemsAsync<T>(IEnumerable<ItemRequest> requests, CancellationToken ct = default)
        where T : class, IBaseItem
    {
        var requestList = requests?.ToList() ?? new List<ItemRequest>();
        var (values, error) = await FetchManyAsync<T>(requestList, ct).ConfigureAwait(false);
        if (error != null)
        {
            _logger?.LogError(error, "{Tag}: Get<{Type}> of {Count} item(s) failed", Tag, typeof(T).Name, requestList.Count);
        }

        return values ?? Enumerable.Empty<T?>();
    }

    // ── Rich (WithResult) API ─────────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<AxlisResult<T>> GetItemByPathWithResultAsync<T>(string path, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetWithResultAsync<T>(path, ItemShape.Full, byId: false, ct);

    /// <inheritdoc/>
    public Task<AxlisResult<T>> GetItemByIdWithResultAsync<T>(string id, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetWithResultAsync<T>(id, ItemShape.Full, byId: true, ct);

    /// <inheritdoc/>
    public Task<AxlisResult<IEnumerable<T?>>> GetItemsByPathsWithResultAsync<T>(
        IEnumerable<string> paths,
        CancellationToken ct = default)
        where T : class, IBaseItem
        => GetItemsWithResultAsync<T>(ToRequests(paths), ct);

    /// <inheritdoc/>
    public Task<AxlisResult<T>> GetItemFlatWithResultAsync<T>(string path, CancellationToken ct = default)
        where T : class, IBaseItem
        => GetWithResultAsync<T>(path, ItemShape.Flat, byId: false, ct);

    /// <inheritdoc/>
    public async Task<AxlisResult<T>> GetItemWithResultAsync<T>(ItemRequest request, CancellationToken ct = default)
        where T : class, IBaseItem
        => BuildResult(await FetchAsync<T>(request, byId: false, ct).ConfigureAwait(false), request.IdOrPath);

    /// <inheritdoc/>
    public async Task<AxlisResult<IEnumerable<T?>>> GetItemsWithResultAsync<T>(
        IEnumerable<ItemRequest> requests,
        CancellationToken ct = default)
        where T : class, IBaseItem
    {
        var requestList = requests?.ToList() ?? new List<ItemRequest>();
        var diagnostics = new AxlisDiagnostics();
        var (values, error) = await FetchManyAsync<T>(requestList, ct).ConfigureAwait(false);
        if (values == null)
        {
            RecordError(diagnostics, error!, string.Join(", ", requestList.Select(request => request.IdOrPath)));
            return new AxlisResult<IEnumerable<T?>> { Diagnostics = diagnostics };
        }

        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] == null)
            {
                AddDiagnostic(diagnostics, $"Item not found: {requestList[i].IdOrPath}", DiagnosticSeverity.Warning);
            }
        }

        return new AxlisResult<IEnumerable<T?>>
        {
            Value = values,
            Diagnostics = diagnostics
        };
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private async Task<T?> GetAsync<T>(string idOrPath, ItemShape shape, bool byId, CancellationToken ct)
        where T : class, IBaseItem
        => LogError(await FetchAsync<T>(ToRequest(idOrPath, shape), byId, ct).ConfigureAwait(false), idOrPath);

    private async Task<AxlisResult<T>> GetWithResultAsync<T>(string idOrPath, ItemShape shape, bool byId, CancellationToken ct)
        where T : class, IBaseItem
        => BuildResult(await FetchAsync<T>(ToRequest(idOrPath, shape), byId, ct).ConfigureAwait(false), idOrPath);

    /// <summary>
    /// Fetches one item through the cache. Every error is a part of the result, except the ones of
    /// <see cref="IItemSource.Resolve"/>: a request that cannot be answered must not look like a missing item.
    /// </summary>
    private async Task<Fetched<T>> FetchAsync<T>(ItemRequest request, bool byId, CancellationToken ct)
        where T : class, IBaseItem
    {
        ArgumentNullException.ThrowIfNull(request);

        // Before the first await, on the thread of the caller.
        var resolved = _fetcher.Source.Resolve(request);
        _logger?.LogDebug("{Tag}: Get<{Type}> [{IdOrPath}] [{Shape}]", Tag, typeof(T).Name, resolved.IdOrPath, resolved.Shape);

        try
        {
            var item = await _fetcher.GetItemAsync(resolved, byId, ct).ConfigureAwait(false);
            return new Fetched<T>(item, MapToTyped<T>(item), null);
        }
        catch (Exception ex)
        {
            return new Fetched<T>(null, null, ex);
        }
    }

    /// <summary>
    /// Fetches several items and stores them in the cache. Errors are returned as in
    /// <see cref="FetchAsync{T}(ItemRequest, bool, CancellationToken)"/>.
    /// </summary>
    private async Task<(List<T?>? Values, Exception? Error)> FetchManyAsync<T>(
        IReadOnlyList<ItemRequest> requests,
        CancellationToken ct)
        where T : class, IBaseItem
    {
        // Before the first await, on the thread of the caller.
        var resolved = requests.Select(_fetcher.Source.Resolve).ToList();
        _logger?.LogDebug("{Tag}: Get<{Type}> of {Count} item(s)", Tag, typeof(T).Name, resolved.Count);

        try
        {
            var items = await _fetcher.GetItemsAsync(resolved, ct).ConfigureAwait(false);
            return (items.Select(MapToTyped<T>).ToList(), null);
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
    }

    // The methods with text parameters never throw for a missing text. Nothing is found for an empty one.
    private static ItemRequest ToRequest(string? idOrPath, ItemShape shape)
        => new(idOrPath ?? string.Empty) { Shape = shape };

    private static IEnumerable<ItemRequest> ToRequests(IEnumerable<string?>? paths)
        => (paths ?? Array.Empty<string?>()).Select(path => ToRequest(path, ItemShape.Full));

    private T? LogError<T>(Fetched<T> fetched, string idOrPath)
        where T : class, IBaseItem
    {
        if (fetched.Error != null)
        {
            _logger?.LogError(fetched.Error, "{Tag}: Get<{Type}> [{IdOrPath}] failed", Tag, typeof(T).Name, idOrPath);
        }

        return fetched.Value;
    }

    /// <summary>
    /// Creates a new strongly-typed wrapper of type <typeparamref name="T"/> around a raw <see cref="IItem"/>.
    /// Returns <c>null</c> when <paramref name="item"/> is null.
    /// </summary>
    private static T? MapToTyped<T>(IItem? item) where T : class, IBaseItem
    {
        if (item == null)
        {
            return null;
        }
        var wrapper = Activator.CreateInstance<T>();
        wrapper.SetInnerItem(item);
        return wrapper;
    }

    private AxlisResult<T> BuildResult<T>(Fetched<T> fetched, string key)
        where T : class, IBaseItem
    {
        var diagnostics = new AxlisDiagnostics();
        if (fetched.Error != null)
        {
            RecordError(diagnostics, fetched.Error, key);
            return new AxlisResult<T> { Diagnostics = diagnostics };
        }

        var item = fetched.Item;
        if (item == null)
        {
            AddDiagnostic(diagnostics, $"Item not found: {key}", DiagnosticSeverity.Warning);
        }

        var metadata = item == null ? null : new SitecoreMetadata
        {
            ItemId = item.Id,
            ItemPath = item.Path,
            ItemVersion = item.Version,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        return new AxlisResult<T>
        {
            Value = fetched.Value,
            Metadata = metadata,
            Diagnostics = diagnostics
        };
    }

    private void RecordError(AxlisDiagnostics diagnostics, Exception ex, string key)
    {
        _logger?.LogError(ex, "{Tag}: Operation failed for key [{Key}]", Tag, key);
        AddDiagnostic(diagnostics, $"Operation failed for [{key}]: {ex.Message}", DiagnosticSeverity.Error);
    }

    private void AddDiagnostic(AxlisDiagnostics diagnostics, string message, DiagnosticSeverity severity)
    {
        if (!_diagnosticsEnabled)
        {
            return;
        }
        diagnostics.Add(message, severity);
        _diagnosticsSink?.OnEvent(new AxlisDiagnosticEvent
        {
            Message = message,
            Severity = severity,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });
    }

    private readonly record struct Fetched<T>(IItem? Item, T? Value, Exception? Error)
        where T : class, IBaseItem;
}
