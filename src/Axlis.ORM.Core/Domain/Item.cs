namespace Axlis.ORM.Core;

/// <summary>
/// The core Sitecore item domain model, returned by <c>ItemConverter</c>
/// and consumed by <c>ExtendedItem</c>, <c>AxesAdapter</c>, and field-type wrappers.
/// </summary>
public sealed class Item : IItem
{
    // Only for items that are filled on demand.
    private readonly ItemReaderValues? _read;

    private readonly string? _displayName;
    private readonly string? _path;
    private readonly bool _hasChildren;
    private string? _url;
    private IItem? _parent;

    // Replaced as a whole and never changed, so a reader sees either the old children or the new ones.
    private volatile ItemChildrenData? _childrenData;

    private IItemTemplate? _template;
    private IReadOnlyCollection<IItemTemplateField>? _fields;
    private IItemLazyLoader? _loader;

    /// <param name="id">Item GUID string.</param>
    /// <param name="path">Full Sitecore path.</param>
    /// <param name="name">Item name.</param>
    /// <param name="displayName">Language-specific display name.</param>
    /// <param name="version">Item version number.</param>
    /// <param name="hasChildren">Whether Sitecore reports this item as having children.</param>
    /// <param name="itemTemplate">Resolved template, or null.</param>
    /// <param name="parent">Parent item, or null when not fetched or root.</param>
    /// <param name="fields">Field collection, or null when not fetched.</param>
    /// <param name="children">Child items, or null when not fetched.</param>
    /// <param name="childrenTotalCount">Authoritative child count from the source (for partial-load detection).</param>
    public Item(
        string id,
        string path,
        string name,
        string? displayName,
        int version,
        bool hasChildren,
        IItemTemplate? itemTemplate,
        IItem? parent,
        List<ItemTemplateField>? fields,
        List<Item>? children,
        int? childrenTotalCount = null)
    {
        Id = id;
        _path = path;
        Name = name;
        _displayName = displayName;
        Version = version;
        _hasChildren = hasChildren;
        _template = itemTemplate;
        _parent = parent;
        _fields = fields?.AsReadOnly();

        if (children != null)
        {
            _childrenData = new ItemChildrenData(children.AsReadOnly(), childrenTotalCount);
        }
    }

    /// <summary>
    /// Initializes an item that reads its parts from <paramref name="reader"/> when they are needed, and keeps
    /// them. It never needs a loader. What is set with one of the setters replaces what the reader returns.
    /// </summary>
    /// <param name="reader">Reads the parts of the item.</param>
    public Item(IItemReader reader)
    {
        _read = new ItemReaderValues(reader ?? throw new ArgumentNullException(nameof(reader)));
        Id = reader.Id;
        Name = reader.Name;
        Version = reader.Version;
    }

    /// <inheritdoc/>
    public string Id { get; }
    /// <inheritdoc/>
    public string Name { get; }
    /// <inheritdoc/>
    public string? DisplayName => _read == null ? _displayName : _read.DisplayName;
    /// <inheritdoc/>
    public string? Path => _read == null ? _path : _read.Path;
    /// <inheritdoc/>
    public string? Url
    {
        get => _read == null ? _url : _read.Url;
        internal set
        {
            if (_read == null)
            {
                _url = value;
            }
            else
            {
                _read.Url = value;
            }
        }
    }

    /// <inheritdoc/>
    public int Version { get; }
    /// <inheritdoc/>
    public bool HasChildren => _read == null ? _hasChildren : _read.HasChildren;

    /// <inheritdoc/>
    public IItemTemplate? Template => _read == null ? _template : _read.Template;

    /// <inheritdoc/>
    public IReadOnlyCollection<IItemTemplateField>? Fields => _fields ?? _read?.Fields;

    /// <inheritdoc/>
    public IItem? Parent => _read == null ? _parent : _read.Parent;

    /// <inheritdoc/>
    public IReadOnlyList<IItem>? Children
    {
        get
        {
            var children = ChildrenData?.Children;
            return children as IReadOnlyList<IItem> ?? children?.ToList();
        }
    }

    /// <summary>
    /// Gets the loader for the parent and children that were not fetched with this item. It loads them from the
    /// same source and in the same language. <c>null</c> for an item that was not fetched by <c>Axlis.ORM</c>, and
    /// for an item with an <see cref="IItemReader"/>, which reads them itself.
    /// </summary>
    public IItemLazyLoader? Loader => Volatile.Read(ref _loader);

    /// <summary>Gets the raw children data container (includes partial-load metadata).</summary>
    public ItemChildrenData? ChildrenData => _childrenData ?? _read?.Children;

    /// <summary>Gets the reader that the item was made with, or <c>null</c> if it was made with its values.</summary>
    public IItemReader? Reader => _read?.Reader;

    /// <summary>Gets a value indicating whether the item is filled on demand.</summary>
    internal bool HasReader => _read != null;

    /// <summary>Gets the fields that the item was made with or that were set. Reads nothing.</summary>
    internal IReadOnlyCollection<IItemTemplateField>? AssignedFields => _fields;

    /// <inheritdoc/>
    public bool AreChildrenLoaded
    {
        get
        {
            if (_read != null)
            {
                return true;
            }

            var childrenData = _childrenData;
            return childrenData is { Loaded: true, IsPartial: false };
        }
    }

    /// <inheritdoc/>
    public bool IsFullyLoaded
    {
        get
        {
            if (_read != null)
                return true;
            if (string.IsNullOrEmpty(Id) || string.IsNullOrEmpty(Name) || string.IsNullOrEmpty(Path))
                return false;
            if (HasChildren && !AreChildrenLoaded)
                return false;
            if (_parent == null && !IsRootPath(Path))
                return false;
            return true;
        }
    }

    /// <summary>Finds a field by its name.</summary>
    /// <param name="name">The Sitecore field name (case-insensitive).</param>
    /// <returns>The field, or <c>null</c> if the item has no field with that name.</returns>
    public IItemTemplateField? FindField(string name)
        => _fields == null
            ? _read?.FindField(name)
            : _fields.FirstOrDefault(f => string.Equals(f.FieldName, name, StringComparison.OrdinalIgnoreCase));

    // ── Mutators (used by ItemConverter and AxesAdapter) ─────────────────────

    /// <summary>Sets the loader, unless the item has one. See <see cref="ItemGraph.AttachLoader"/>.</summary>
    internal void SetLoader(IItemLazyLoader loader) => Interlocked.CompareExchange(ref _loader, loader, null);

    /// <summary>Sets the parent item (called by <c>ItemConverter</c> to wire up the tree).</summary>
    public void SetParent(IItem? parent)
    {
        if (_read == null)
        {
            _parent = parent;
        }
        else
        {
            _read.Parent = parent;
        }
    }

    /// <summary>Sets the template (called by <c>ItemConverter</c>).</summary>
    public void SetTemplate(IItemTemplate? template)
    {
        if (_read == null)
        {
            _template = template;
        }
        else
        {
            _read.Template = template;
        }
    }

    /// <summary>Sets the field collection (called by <c>ItemConverter</c>).</summary>
    public void SetFields(IReadOnlyCollection<IItemTemplateField>? fields)
    {
        if (fields?.Count > 0)
        {
            _fields = fields;
        }
    }

    /// <summary>Sets or replaces the children data (called by <c>AxesAdapter</c> on lazy re-fetch).</summary>
    public void SetChildrenData(IReadOnlyCollection<IItem>? children, int? totalCount = null)
    {
        if (children != null)
        {
            _childrenData = new ItemChildrenData(children, totalCount);
        }
    }

    /// <summary>Sets or replaces the children data, with the cursor to load the rest of the children with.</summary>
    public void SetChildrenData(IReadOnlyCollection<IItem>? children, int? totalCount, string? endCursor)
    {
        if (children != null)
        {
            _childrenData = new ItemChildrenData(children, totalCount, endCursor);
        }
    }

    /// <summary>Returns the children data container, or null if children were not loaded.</summary>
    public ItemChildrenData? GetChildrenData() => ChildrenData;

    // ─────────────────────────────────────────────────────────────────────────

    private static bool IsRootPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        var normalized = path!.TrimEnd('/');
        if (normalized.Length == 0)
        {
            normalized = "/";
        }
        return string.Equals(normalized, "/sitecore", StringComparison.OrdinalIgnoreCase);
    }
}
