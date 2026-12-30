using System.Globalization;
using Axlis.Migration.Catalog.Serialization;

namespace Axlis.Migration.Catalog;

/// <summary>
/// Reads templates from the serialized items of a project: the YAML files of Unicorn, Sitecore CLI and TDS, and
/// the older <c>.item</c> files of TDS. Other files and other items are left out, and so are fields of templates
/// that the folder does not have.
/// </summary>
public sealed class SerializedItemsSource : ICatalogSource
{
    // The item with default values can have the template of the item it belongs to. It is not a template or a field.
    private const string StandardValuesName = "__Standard Values";

    private readonly string _folder;

    /// <summary>Creates the source.</summary>
    /// <param name="folder">The folder to read, with all its subfolders.</param>
    public SerializedItemsSource(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = folder;
    }

    /// <inheritdoc/>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public async Task<TemplateCatalog> ReadAsync(CancellationToken cancellationToken = default)
    {
        var items = await ReadItemsAsync(cancellationToken).ConfigureAwait(false);
        var templatePaths = items.Values
            .Where(item => item.TemplateId == TemplateItemIds.Template)
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fields = items.Values
            .Where(item => item.TemplateId == TemplateItemIds.Field && IsInTemplate(item, templatePaths))
            .Select(item => (Section: FindSection(item, items), Item: item))
            .ToLookup(pair => pair.Section.ParentId, pair => CreateField(pair.Item, pair.Section));

        return new TemplateCatalog(items.Values
            .Where(item => item.TemplateId == TemplateItemIds.Template)
            .Select(item => new CatalogTemplate
            {
                Id = item.Id,
                Name = item.Name,
                Path = item.Path,
                BaseTemplateIds = ReadBaseTemplates(item),
                Fields = fields[item.Id].ToList(),
            }));
    }

    private async Task<Dictionary<Guid, SerializedItem>> ReadItemsAsync(CancellationToken cancellationToken)
    {
        var items = new Dictionary<Guid, SerializedItem>();

        // Sorted, so the same folder always reports the same problem first.
        var files = Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories)
            .Where(SerializedItemReader.CanRead)
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var item = await SerializedItemReader.ReadAsync(file, cancellationToken).ConfigureAwait(false);
            if (item is null || item.Name.Equals(StandardValuesName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!items.TryAdd(item.Id, item))
            {
                throw new CatalogFormatException(
                    $"Item {item.Id} ('{item.Path}') is in two files: {items[item.Id].File} and {file}.");
            }
        }

        return items;
    }

    // A project can serialize one field of a template that it does not own, for example to change a setting of a
    // Sitecore field. That template is not in the catalog, so the field is left out too.
    private static bool IsInTemplate(SerializedItem field, HashSet<string> templatePaths)
    {
        for (var end = field.Path.LastIndexOf('/'); end > 0; end = field.Path.LastIndexOf('/', end - 1))
        {
            if (templatePaths.Contains(field.Path[..end]))
            {
                return true;
            }
        }

        return false;
    }

    private static SerializedItem FindSection(SerializedItem field, Dictionary<Guid, SerializedItem> items)
    {
        var section = FindParent(field, items, TemplateItemIds.Section, "template section");
        FindParent(section, items, TemplateItemIds.Template, "template");
        return section;
    }

    private static SerializedItem FindParent(SerializedItem item, Dictionary<Guid, SerializedItem> items, Guid templateId, string kind)
        => items.TryGetValue(item.ParentId, out var parent) && parent.TemplateId == templateId
            ? parent
            : throw Error(item, $"its parent {item.ParentId} is not a {kind} in the folder.");

    private static CatalogField CreateField(SerializedItem item, SerializedItem section)
    {
        var type = item.GetValue(TemplateItemIds.Type);
        return new CatalogField
        {
            Id = item.Id,
            Name = item.Name,
            Type = string.IsNullOrWhiteSpace(type) ? throw Error(item, "the field has no type.") : type,
            Section = section.Name,
            Shared = item.GetValue(TemplateItemIds.Shared) == "1",
            Unversioned = item.GetValue(TemplateItemIds.Unversioned) == "1",
        };
    }

    /// <summary>Reads the list of IDs. Sitecore separates them with '|', and the YAML files put each on its own line.</summary>
    private static List<Guid> ReadBaseTemplates(SerializedItem item)
        => (item.GetValue(TemplateItemIds.BaseTemplates) ?? string.Empty)
            .Split(new[] { '|', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(text => Guid.TryParse(text, CultureInfo.InvariantCulture, out var id)
                ? id
                : throw Error(item, $"the base template '{text}' is not an ID."))
            .ToList();

    private static CatalogFormatException Error(SerializedItem item, string message)
        => new($"'{item.Path}' in {item.File}: {message}");
}
