using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi.Rules;
using Sitecore.Data;
using Sitecore.Data.Fields;
using Sitecore.Data.Managers;
using Sitecore.Links;
using Sitecore.Resources.Media;
using Item = Axlis.ORM.Core.Item;
using MediaItem = Sitecore.Data.Items.MediaItem;
using SitecoreItem = Sitecore.Data.Items.Item;

namespace Axlis.ORM.SitecoreApi;

/// <summary>Reads the parts of an item from the Sitecore item when they are needed.</summary>
internal sealed class SitecoreItemReader(SitecoreItem item, ReadContext context) : IItemReader
{
    /// <summary>Gets the Sitecore item that is read.</summary>
    public SitecoreItem Source => item;

    public string Id => Values.Id(item.ID.Guid);

    public string Name => item.Name;

    public int Version => item.Version.Number;

    public string? DisplayName => context.Run(() => item.DisplayName);

    public string? Path => context.Run(() => item.Paths.FullPath);

    public string? Url => context.Run(() => GetUrl(item, context));

    public bool HasChildren => context.Run(() => item.HasChildren);

    public IItemTemplate? Template => new ItemTemplate(
        Values.Id(item.TemplateID.Guid),
        context.Run(() => item.TemplateName),
        () => context.Run(() => GetBaseTemplateIds(item)));

    /// <summary>Returns the item for the models, which reads its parts with a new reader.</summary>
    public static Item Wrap(SitecoreItem item, ReadContext context) => new(new SitecoreItemReader(item, context));

    /// <summary>
    /// Whether the item has content in its language. Sitecore also returns an item without any version, and all its
    /// texts are empty then.
    /// </summary>
    public static bool HasContent(SitecoreItem? item) => item != null && (item.IsFallback || item.Versions.Count > 0);

    public ItemTemplateField? FindField(string name)
        => string.IsNullOrEmpty(name)
            ? null
            : context.Run(() => item.Fields[name] is { } field ? SitecoreFieldReader.Read(field, item, context) : null);

    public IReadOnlyList<ItemTemplateField> ReadFields()
        => context.Run(() =>
        {
            item.Fields.ReadAll();
            return item.Fields
                .Cast<Field>()
                .Where(field => !string.IsNullOrEmpty(field.Name))
                .Select(field => SitecoreFieldReader.Read(field, item, context))
                .ToList();
        });

    // Folders often exist in one language only. The parent is returned without content too, so that the path to
    // the root has no holes.
    public Item? ReadParent() => context.Run(() => item.Parent is { } parent ? Wrap(parent, context) : null);

    public IReadOnlyList<Item> ReadChildren() => context.Run(() => WrapAll(item.GetChildren(), context));

    // Sitecore keeps its templates in memory. The list has the direct and indirect base templates.
    private static IReadOnlyCollection<string> GetBaseTemplateIds(SitecoreItem item)
        => TemplateManager.GetTemplate(item)?.GetBaseTemplates().Select(template => Values.Id(template.ID.Guid)).ToList() ?? [];

    /// <summary>Returns the items that have content.</summary>
    public static IReadOnlyList<Item> WrapAll(IEnumerable<SitecoreItem?> items, ReadContext context)
        => items.Where(HasContent).Select(found => Wrap(found!, context)).ToList();

    /// <summary>Returns the address of a page or a media item. Call it in the context.</summary>
    public static string GetUrl(SitecoreItem item, ReadContext context)
    {
        if (item.Paths.IsMediaItem)
        {
            return MediaManager.GetMediaUrl(new MediaItem(item));
        }

        // Sitecore returns a copy of the options.
        var options = LinkManager.GetDefaultUrlBuilderOptions();
        options.Language = context.Language;
        return LinkManager.GetItemUrl(item, options);
    }
}
