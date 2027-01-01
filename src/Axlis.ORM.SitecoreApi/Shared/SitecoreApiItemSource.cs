using Axlis.ORM.Services;
using Axlis.ORM.SitecoreApi.Rules;
using Sitecore.Configuration;
using Sitecore.Data;
using Sitecore.Globalization;
using Context = Sitecore.Context;
using Item = Axlis.ORM.Core.Item;
using SitecoreItem = Sitecore.Data.Items.Item;
using Version = Sitecore.Data.Version;

namespace Axlis.ORM.SitecoreApi;

/// <summary>
/// Reads items through the Sitecore API, for code that runs inside a Sitecore site.
/// </summary>
/// <remarks>
/// Parts of a request that are not set come from <c>Sitecore.Context</c>. All work is done on the thread of the
/// caller, also by the methods that return a task. The parts of an item are read when they are needed, so
/// <see cref="ItemRequest.Shape"/> makes no difference.
/// </remarks>
public sealed class SitecoreApiItemSource : IItemSource
{
    /// <inheritdoc/>
    public string Name => "sitecore-api";

    /// <inheritdoc/>
    public ItemSourceCapabilities Capabilities
        => ItemSourceCapabilities.Language
            | ItemSourceCapabilities.Site
            | ItemSourceCapabilities.Database
            | ItemSourceCapabilities.Version;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The database, language or site does not exist.</exception>
    /// <exception cref="InvalidOperationException">
    /// The database or language is not set, and there is no Sitecore context to take it from.
    /// </exception>
    public ItemRequest Resolve(ItemRequest request)
        => RequestRules.Resolve(request ?? throw new ArgumentNullException(nameof(request)), SitecoreState.Instance);

    /// <summary>Returns an item for the models from an item that was already read.</summary>
    /// <remarks>
    /// Related items are read in the language and database of the item, with the current user and site. The item is
    /// returned as it is, also if it has no content in its language.
    /// </remarks>
    /// <param name="item">The Sitecore item, or <c>null</c>.</param>
    /// <returns>The item, or <c>null</c> if <paramref name="item"/> is <c>null</c>.</returns>
    public Item? Wrap(SitecoreItem? item)
        => item == null
            ? null
            : SitecoreItemReader.Wrap(item, ReadContext.Create(Context.Site, item.Language, item.Database));

    /// <inheritdoc/>
    public Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default)
        => Complete<IItem?>(() => GetItem(request), ct);

    /// <inheritdoc/>
    public Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default)
        => Complete<IReadOnlyList<IItem?>>(
            () => (requests ?? throw new ArgumentNullException(nameof(requests))).Select(GetItem).ToList(),
            ct);

    /// <inheritdoc/>
    /// <remarks>Returns all children in one page.</remarks>
    public Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default)
        => Complete(
            () => GetItem(parent) is { } item
                ? new ItemChildrenPage(after == null ? item.Children ?? [] : [], hasNext: false, endCursor: null)
                : null,
            ct);

    /// <summary>Returns the Sitecore item that an item for the models was made from.</summary>
    /// <param name="item">The item, for example the <c>InnerItem</c> of a model, or <c>null</c>.</param>
    /// <returns>The Sitecore item, or <c>null</c> if the item does not come from the Sitecore API.</returns>
    public static SitecoreItem? Unwrap(IItem? item) => ((item as Item)?.Reader as SitecoreItemReader)?.Source;

    /// <summary>Returns the Sitecore item behind a model.</summary>
    /// <param name="model">The model, or <c>null</c>.</param>
    /// <returns>
    /// The Sitecore item, or <c>null</c> if the model has no item, for example one that was made by hand, or if its item
    /// does not come from the Sitecore API.
    /// </returns>
    public static SitecoreItem? Unwrap(IBaseItem? model) => Unwrap(model?.InnerItem);

    /// <summary>Returns the item, or <c>null</c> if it does not exist or has no content in the language.</summary>
    internal Item? GetItem(ItemRequest request)
    {
        var resolved = Resolve(request);
        if (string.IsNullOrWhiteSpace(resolved.IdOrPath))
        {
            return null;
        }

        var context = ReadContext.Create(
            SitecoreState.GetSite(resolved.Site),
            Language.Parse(resolved.Language),
            Factory.GetDatabase(resolved.Database));

        return context.Run(() =>
        {
            var version = resolved.Version is { } number ? Version.Parse(number) : Version.Latest;
            var item = Values.ParseId(resolved.IdOrPath) is { } id
                ? context.Database.GetItem(new ID(id), context.Language, version)
                : context.Database.GetItem(resolved.IdOrPath.Trim(), context.Language, version);
            return SitecoreItemReader.HasContent(item) && (resolved.Version == null || HasVersion(item, version))
                ? SitecoreItemReader.Wrap(item, context)
                : null;
        });
    }

    // Sitecore can return an empty item for a version that does not exist.
    private static bool HasVersion(SitecoreItem item, Version version)
        => item.IsFallback || item.Versions.GetVersionNumbers().Any(existing => existing.Number == version.Number);

    // No Task.Run and no await: the Sitecore context belongs to this thread.
    private static Task<T> Complete<T>(Func<T> read, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(ct);
        }

        try
        {
            return Task.FromResult(read());
        }
        catch (Exception ex)
        {
            return Task.FromException<T>(ex);
        }
    }
}
