using Axlis.ORM.Services;
using Item = Axlis.ORM.Core.Item;

namespace Axlis.ORM.SitecoreApi;

/// <summary>Makes models of the items from <see cref="SitecoreApiItemSource"/>.</summary>
internal sealed class SitecoreApiFacade(SitecoreApiItemSource source) : ISitecoreFacadeSync
{
    public T? GetItemByPath<T>(string path) where T : class, IBaseItem => GetItem<T>(new ItemRequest(path));

    public T? GetItemById<T>(string id) where T : class, IBaseItem => GetItem<T>(new ItemRequest(id));

    public T? GetItem<T>(ItemRequest request) where T : class, IBaseItem => Map<T>(source.GetItem(request));

    public IReadOnlyList<T?> GetItems<T>(IEnumerable<ItemRequest> requests) where T : class, IBaseItem
        => (requests ?? throw new ArgumentNullException(nameof(requests))).Select(GetItem<T>).ToList();

    private static T? Map<T>(Item? item) where T : class, IBaseItem
    {
        if (item == null)
        {
            return null;
        }

        var model = Activator.CreateInstance<T>();
        model.SetInnerItem(item);
        return model;
    }
}
