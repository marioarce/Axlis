using System.Runtime.CompilerServices;
using Axlis.ORM.Core;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;

namespace Axlis.ORM.LazyLoader;

/// <summary>
/// Loads the missing parents and children of the items that one request fetched, from the same source and in
/// the same language, site and database. The version is left out, because version numbers belong to one item.
/// </summary>
internal sealed class RequestItemLoader : IItemLazyLoader, IItemChildrenLoader, IBaseTemplateLoader
{
    private const string Tag = "axlis.lazy";

    // One lock per item, so that threads that need the same children load them once. Shared by all loaders,
    // because the fallback loader and the item's own one can work on the same item.
    private static readonly ConditionalWeakTable<Item, object> ChildrenLocks = new();

    private readonly ItemFetcher _fetcher;
    private readonly ItemRequest? _origin;

    /// <summary>Initializes a new instance of <see cref="RequestItemLoader"/>.</summary>
    /// <param name="fetcher">Fetches the items.</param>
    /// <param name="origin">
    /// The resolved request that the items came from, or <c>null</c> to use the language, site and database that
    /// are current in the source when something is loaded.
    /// </param>
    public RequestItemLoader(ItemFetcher fetcher, ItemRequest? origin)
    {
        _fetcher = fetcher;
        _origin = origin;
    }

    /// <inheritdoc/>
    public Item? LoadItem(string idOrPath)
    {
        _fetcher.Logger?.LogDebug("{Tag}: Lazy-loading item [{IdOrPath}]", Tag, idOrPath);

        try
        {
            return _fetcher.GetItemAsync(CreateRequest(idOrPath), byId: true).GetAwaiter().GetResult() as Item;
        }
        catch (Exception ex)
        {
            _fetcher.Logger?.LogError(ex, "{Tag}: Failed to lazy-load item [{IdOrPath}]", Tag, idOrPath);
            return null;
        }
    }

    /// <inheritdoc/>
    public bool TryLoadRemainingChildren(Item item)
    {
        lock (ChildrenLocks.GetValue(item, _ => new object()))
        {
            if (item.ChildrenData?.IsPartial == false)
            {
                return true;
            }

            try
            {
                var children = LoadRemainingChildrenAsync(item).GetAwaiter().GetResult();
                item.SetChildrenData(children, children.Count);
                return true;
            }
            catch (Exception ex)
            {
                _fetcher.Logger?.LogError(ex, "{Tag}: Failed to load all children of [{Id}]", Tag, item.Id);
                Report($"Failed to load all children of [{item.Path}]: {ex.Message}", nameof(TryLoadRemainingChildren));
                return false;
            }
        }
    }

    /// <inheritdoc/>
    public bool TryLoadBaseTemplates(IReadOnlyCollection<Item> items)
    {
        try
        {
            _fetcher.LoadBaseTemplatesAsync(items, CreateRequest).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception ex)
        {
            var paths = string.Join(", ", items.Take(3).Select(item => item.Path));
            _fetcher.Logger?.LogError(ex, "{Tag}: Failed to load the base templates of {Count} item(s), such as [{Paths}]", Tag, items.Count, paths);
            Report(
                $"Failed to load the base templates of {items.Count} item(s), such as [{paths}]: {ex.Message}",
                nameof(TryLoadBaseTemplates));
            return false;
        }
    }

    private void Report(string message, string member)
        => _fetcher.DiagnosticsSink?.OnEvent(new AxlisDiagnosticEvent
        {
            Message = message,
            Severity = DiagnosticSeverity.Error,
            CallerMember = member,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });

    private async Task<List<IItem>> LoadRemainingChildrenAsync(Item item)
    {
        var request = CreateRequest(item.Id);
        var loader = _origin == null ? new RequestItemLoader(_fetcher, request) : this;

        // Without a cursor there is no place to go on from, so the children are loaded from the start.
        var cursor = item.ChildrenData?.EndCursor;
        var children = new List<IItem>();
        if (cursor != null && item.Children != null)
        {
            children.AddRange(item.Children);
        }

        ItemChildrenPage page;
        do
        {
            page = await _fetcher.Source.GetChildrenAsync(request, cursor).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The item no longer exists.");

            if (page.HasNext && (string.IsNullOrEmpty(page.EndCursor) || page.EndCursor == cursor))
            {
                throw new InvalidOperationException("The response has more children but no cursor to load them.");
            }

            foreach (var child in page.Items)
            {
                if (child is Item childItem)
                {
                    ItemGraph.AttachLoader(childItem, loader);
                    childItem.SetParent(item);
                }

                children.Add(child);
            }

            cursor = page.EndCursor;
        }
        while (page.HasNext);

        return children;
    }

    private ItemRequest CreateRequest(string idOrPath)
        => _origin == null
            ? _fetcher.Source.Resolve(new ItemRequest(idOrPath))
            : new ItemRequest(idOrPath)
            {
                Language = _origin.Language,
                Site = _origin.Site,
                Database = _origin.Database
            };
}
