using Axlis.ORM.Services;

namespace Axlis.ORM;

/// <summary>
/// Lets the facade and the lazy loader use an <see cref="ISitecoreService"/> that is not an
/// <see cref="IItemSource"/>, such as one written before item sources existed. Such a service has no
/// parameters for the language or any other optional part of a request, so none is supported.
/// </summary>
internal sealed class ServiceItemSource : IItemSource
{
    private readonly ISitecoreService _service;

    private ServiceItemSource(ISitecoreService service) => _service = service;

    /// <inheritdoc/>
    public string Name => "custom";

    /// <inheritdoc/>
    public ItemSourceCapabilities Capabilities => ItemSourceCapabilities.None;

    /// <summary>Returns the service itself if it is an item source, or an adapter for it.</summary>
    /// <param name="service">The service.</param>
    public static IItemSource From(ISitecoreService service)
        => service as IItemSource ?? new ServiceItemSource(service);

    /// <inheritdoc/>
    public ItemRequest Resolve(ItemRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var feature = !string.IsNullOrEmpty(request.Language) ? nameof(request.Language)
            : !string.IsNullOrEmpty(request.Site) ? nameof(request.Site)
            : !string.IsNullOrEmpty(request.Database) ? nameof(request.Database)
            : request.Version != null ? nameof(request.Version)
            : null;

        return feature == null
            ? request
            : throw new NotSupportedException(
                $"The {Name} source does not support {feature}, because {_service.GetType().Name} does not implement {nameof(IItemSource)}.");
    }

    /// <inheritdoc/>
    public Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
    {
        var resolved = Resolve(request);
        return resolved.Shape == ItemShape.Flat ? _service.GetItemFlatAsync(resolved.IdOrPath, ct)
            : Guid.TryParse(resolved.IdOrPath, out _) ? GetItemByIdAsync(resolved.IdOrPath, ct)
            : _service.GetItemByPathAsync(resolved.IdOrPath, ct);
    }

    /// <summary>Fetches a full item with the method of the service for IDs, whatever the ID looks like.</summary>
    /// <param name="id">The item ID.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task<IItem?> GetItemByIdAsync(string id, CancellationToken ct) => _service.GetItemByIdAsync(id, ct);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        // The service has a batch method for full items only.
        var resolved = requests.Select(Resolve).ToList();
        var paths = resolved.Where(request => request.Shape == ItemShape.Full).Select(request => request.IdOrPath).ToList();
        var flatItems = Task.WhenAll(resolved
            .Where(request => request.Shape == ItemShape.Flat)
            .Select(request => _service.GetItemFlatAsync(request.IdOrPath, ct)));
        var fullItems = paths.Count > 0
            ? await _service.GetItemsByPathsAsync(paths, ct).ConfigureAwait(false)
            : new Dictionary<string, IItem?>();

        var flatQueue = new Queue<IItem?>(await flatItems.ConfigureAwait(false));
        return resolved
            .Select(request => request.Shape == ItemShape.Flat ? flatQueue.Dequeue()
                : fullItems.TryGetValue(request.IdOrPath, out var item) ? item : null)
            .ToList();
    }

    /// <inheritdoc/>
    public Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default)
        => _service is ISitecoreChildrenService childrenService
            ? childrenService.GetChildrenPageAsync(Resolve(parent).IdOrPath, after, ct)
            : throw new NotSupportedException(
                $"{_service.GetType().Name} does not implement {nameof(ISitecoreChildrenService)}.");
}
