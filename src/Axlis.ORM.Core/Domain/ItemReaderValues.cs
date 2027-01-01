using System.Collections.Concurrent;

namespace Axlis.ORM.Core;

/// <summary>What an <see cref="Item"/> has read from its <see cref="IItemReader"/> so far.</summary>
internal sealed class ItemReaderValues(IItemReader reader)
{
    private readonly ConcurrentDictionary<string, ItemTemplateField?> _fieldsByName = new(StringComparer.OrdinalIgnoreCase);

    private ReadOnce<string?> _displayName;
    private ReadOnce<string?> _path;
    private ReadOnce<string?> _url;
    private ReadOnce<bool> _hasChildren;
    private ReadOnce<IItemTemplate?> _template;
    private ReadOnce<IReadOnlyCollection<IItemTemplateField>> _fields;
    private ReadOnce<IItem?> _parent;
    private ReadOnce<ItemChildrenData> _children;

    public IItemReader Reader => reader;

    public string? DisplayName => _displayName.Get(() => reader.DisplayName);

    public string? Path => _path.Get(() => reader.Path);

    public string? Url
    {
        get => _url.Get(() => reader.Url);
        set => _url.Set(value);
    }

    public bool HasChildren => _hasChildren.Get(() => reader.HasChildren);

    public IItemTemplate? Template
    {
        get => _template.Get(() => reader.Template);
        set => _template.Set(value);
    }

    public IItem? Parent
    {
        get => _parent.Get(reader.ReadParent);
        set => _parent.Set(value);
    }

    public ItemChildrenData Children => _children.Get(() => new ItemChildrenData(reader.ReadChildren()));

    public IReadOnlyCollection<IItemTemplateField> Fields => _fields.Get(ReadFields);

    // Without a name there is no field, as for an item that has all its fields already.
    public ItemTemplateField? FindField(string? name)
        => name == null ? null : _fieldsByName.GetOrAdd(name, reader.FindField);

    // A field that was already read by its name stays the same object.
    private IReadOnlyCollection<IItemTemplateField> ReadFields()
        => reader.ReadFields()
            .Select(field => _fieldsByName.GetOrAdd(field.Name, field) is { } known && known.Id == field.Id ? known : field)
            .ToList()
            .AsReadOnly();
}
