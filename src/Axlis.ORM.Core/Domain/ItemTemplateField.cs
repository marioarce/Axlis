#if NET8_0_OR_GREATER
using System.Text.Json;
using Axlis.ORM.Core.GraphQL;
#endif

namespace Axlis.ORM.Core;

/// <summary>
/// Concrete implementation of <see cref="IItemTemplateField"/> carrying all field data
/// returned by the Sitecore Headless GraphQL API, including typed values for every
/// Sitecore field category (text, boolean, image, link, lookup, multilist, date, number).
/// </summary>
public sealed class ItemTemplateField : IItemTemplateField
{
    private static readonly ItemFieldValues NoValues = new();

    private readonly Func<ItemFieldValues>? _readValues;
    private readonly Func<Item?>? _readTargetItem;
    private readonly Func<IReadOnlyList<Item>>? _readTargetItems;

    private ReadOnce<ItemFieldValues> _values;
    private ReadOnce<IReadOnlyList<Item>?> _targetItems;
    private ReadOnce<Item?> _targetItem;

    private ItemTemplateField(string id, string name)
    {
        Id = id;
        Name = name;
        Typename = string.Empty;
    }

    /// <summary>
    /// Creates a field from its raw text and, where the source has them, its typed values.
    /// </summary>
    public ItemTemplateField(
        string id,
        string name,
        string? value,
        string typename,
        bool? boolValue = null,
        double? numberValue = null,
        long? dateValue = null,
        string? description = null,
        string? extension = null,
        string? keywords = null,
        int? height = null,
        int? width = null,
        int? size = null,
        string? src = null,
        string? title = null,
        string? linkType = null,
        string? text = null,
        string? target = null,
        int? count = null,
        IReadOnlyList<string?>? targetIds = null,
        IReadOnlyList<Item>? targetItems = null,
        string? targetId = null,
        Item? targetItem = null,
        bool isTargetItemsLoaded = true,
        bool isTargetItemLoaded = true)
    {
        Id = id;
        Name = name;
        StringValue = value;
        Typename = typename;
        _values.Set(new ItemFieldValues
        {
            BoolValue = boolValue,
            NumberValue = numberValue,
            DateValue = dateValue,
            Description = description,
            Extension = extension,
            Keywords = keywords,
            Height = height,
            Width = width,
            Size = size,
            Src = src,
            Title = title,
            LinkType = linkType,
            Text = text,
            Target = target,
            Count = count,
            TargetIds = targetIds,
            TargetId = targetId
        });
        if (targetItems != null) _targetItems.Set(targetItems);
        if (targetItem != null) _targetItem.Set(targetItem);
        IsTargetItemsLoaded = isTargetItemsLoaded;
        IsTargetItemLoaded = isTargetItemLoaded;
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Full constructor used by <c>ItemConverter</c>.
    /// </summary>
    public ItemTemplateField(
        string id,
        string name,
        string? value,
        JsonElement? jsonElement,
        string typename,
        bool? boolValue = null,
        double? numberValue = null,
        long? dateValue = null,
        string? description = null,
        string? extension = null,
        string? keywords = null,
        int? height = null,
        int? width = null,
        int? size = null,
        string? src = null,
        string? title = null,
        string? linkType = null,
        string? text = null,
        string? target = null,
        int? count = null,
        IReadOnlyList<string?>? targetIds = null,
        IReadOnlyList<Item>? targetItems = null,
        string? targetId = null,
        Item? targetItem = null,
        bool isTargetItemsLoaded = true,
        bool isTargetItemLoaded = true)
        : this(
            id,
            name,
            value,
            typename,
            boolValue,
            numberValue,
            dateValue,
            description,
            extension,
            keywords,
            height,
            width,
            size,
            src,
            title,
            linkType,
            text,
            target,
            count,
            targetIds,
            targetItems,
            targetId,
            targetItem,
            isTargetItemsLoaded,
            isTargetItemLoaded)
    {
        JsonValue = jsonElement;
    }

    /// <summary>Creates a field of a GraphQL response from values that were read already.</summary>
    internal ItemTemplateField(GraphQLFieldData data, ItemFieldValues values, Item? targetItem)
    {
        Id = data.Id;
        Name = data.Name ?? string.Empty;
        StringValue = data.Value;
        Typename = data.Typename;
        JsonValue = data.JsonValue;
        IsTargetItemLoaded = targetItem != null;
        _values.Set(values);
        if (targetItem != null) _targetItem.Set(targetItem);
    }
#endif

    /// <summary>
    /// Creates a field that gets everything except its raw text on first use. For sources that have the item at
    /// hand, where the other values need work. Every function runs once, or once for each of several threads that
    /// need the value at the same moment. All of them get the same result.
    /// </summary>
    /// <param name="id">The field ID.</param>
    /// <param name="name">The field name.</param>
    /// <param name="value">The raw text.</param>
    /// <param name="typename">The field type.</param>
    /// <param name="shared">Whether all languages and versions share the field.</param>
    /// <param name="unversioned">Whether all versions of a language share the field.</param>
    /// <param name="readValues">Returns the other values, or <c>null</c> for a field that has only its text.</param>
    /// <param name="readTargetItem">Returns the item of a field that references one item.</param>
    /// <param name="readTargetItems">Returns the items of a field that references several items.</param>
    public ItemTemplateField(
        string id,
        string name,
        string? value,
        string typename,
        bool shared,
        bool unversioned,
        Func<ItemFieldValues>? readValues = null,
        Func<Item?>? readTargetItem = null,
        Func<IReadOnlyList<Item>>? readTargetItems = null)
    {
        Id = id;
        Name = name;
        StringValue = value;
        Typename = typename;
        Shared = shared;
        Unversioned = unversioned;
        IsTargetItemsLoaded = true;
        IsTargetItemLoaded = true;
        _readValues = readValues;
        _readTargetItem = readTargetItem;
        _readTargetItems = readTargetItems;
    }

    /// <summary>Returns a sentinel empty field for the given field name (used when a field is missing on an item).</summary>
    public static ItemTemplateField Empty(string fieldName) => new(string.Empty, fieldName);

    // IItemTemplateField
    /// <inheritdoc/>
    public string? FieldId => Id;
    /// <inheritdoc/>
    public string? FieldName => Name;
    /// <inheritdoc/>
    public string? FieldValue => StringValue;
    /// <inheritdoc/>
    public string? FieldType => Typename;
    /// <inheritdoc/>
    public bool Shared { get; }
    /// <inheritdoc/>
    public bool Unversioned { get; }

    // Raw/internal properties accessed by field-type wrappers
    /// <summary>Gets the field ID.</summary>
    public string Id { get; }
    /// <summary>Gets the field name.</summary>
    public string Name { get; }
    /// <summary>Gets the string value of the field.</summary>
    public string? StringValue { get; }
    /// <summary>Gets the GraphQL __typename (e.g. "TextField", "ImageField").</summary>
    public string Typename { get; }
#if NET8_0_OR_GREATER
    /// <summary>Gets the raw JSON element of the field, if available.</summary>
    public JsonElement? JsonValue { get; }
#endif

    /// <summary>
    /// Gets the text for the reader, with internal links replaced by addresses. <c>null</c> if it is the same as
    /// <see cref="StringValue"/>.
    /// </summary>
    public string? ResolvedValue => Values.ResolvedValue;

    // Typed values
    /// <summary>Gets the boolean value (CheckboxField).</summary>
    public bool? BoolValue => Values.BoolValue;
    /// <summary>Gets the number value (NumberField).</summary>
    public double? NumberValue => Values.NumberValue;
    /// <summary>Gets the date value as Unix ms (DateField).</summary>
    public long? DateValue => Values.DateValue;

    // ImageField
    /// <summary>Gets the image description / alt text.</summary>
    public string? Description => Values.Description;
    /// <summary>Gets the file extension.</summary>
    public string? Extension => Values.Extension;
    /// <summary>Gets the image keywords.</summary>
    public string? Keywords => Values.Keywords;
    /// <summary>Gets the image height in pixels.</summary>
    public int? Height => Values.Height;
    /// <summary>Gets the image width in pixels.</summary>
    public int? Width => Values.Width;
    /// <summary>Gets the file size in bytes.</summary>
    public int? Size => Values.Size;
    /// <summary>Gets the image or file source URL.</summary>
    public string? Src => Values.Src;
    /// <summary>Gets the image title attribute.</summary>
    public string? Title => Values.Title;

    // LinkField (HyperlinkField)
    /// <summary>Gets the link type (e.g. "external", "internal").</summary>
    public string? LinkType => Values.LinkType;
    /// <summary>Gets the link display text.</summary>
    public string? Text => Values.Text;
    /// <summary>Gets the link target attribute (e.g. "_blank").</summary>
    public string? Target => Values.Target;

    /// <summary>Gets the anchor of the link, without the leading #.</summary>
    public string? Anchor => Values.Anchor;
    /// <summary>Gets the CSS class of the link.</summary>
    public string? CssClass => Values.CssClass;
    /// <summary>Gets the query text of the link, without the leading question mark.</summary>
    public string? QueryString => Values.QueryString;

    // MultilistField
    /// <summary>Gets the count of referenced items.</summary>
    public int? Count => Values.Count;
    /// <summary>Gets the referenced item IDs (MultilistField).</summary>
    public IReadOnlyList<string?>? TargetIds => Values.TargetIds;
    /// <summary>Gets the referenced items (MultilistField), already converted to <see cref="Item"/>.</summary>
    public IReadOnlyList<Item>? TargetItems => _readTargetItems == null ? _targetItems.Current : _targetItems.Get(_readTargetItems);

    // LookupField (ItemReferenceField)
    /// <summary>Gets the referenced item ID (LookupField / Droplink).</summary>
    public string? TargetId => Values.TargetId;
    /// <summary>Gets the referenced item (LookupField / Droplink), already converted to <see cref="Item"/>.</summary>
    public Item? TargetItem => _readTargetItem == null ? _targetItem.Current : _targetItem.Get(_readTargetItem);

    /// <summary>Gets a value indicating whether <see cref="TargetItems"/> was fetched (vs. truncated by query depth).</summary>
    public bool IsTargetItemsLoaded { get; }
    /// <summary>Gets a value indicating whether <see cref="TargetItem"/> was fetched (vs. truncated by query depth).</summary>
    public bool IsTargetItemLoaded { get; }

    /// <summary>Gets the referenced item if it is already there. Reads nothing.</summary>
    internal Item? LoadedTargetItem => _targetItem.Current;

    /// <summary>Gets the referenced items if they are already there. Reads nothing.</summary>
    internal IReadOnlyList<Item>? LoadedTargetItems => _targetItems.Current;

    private ItemFieldValues Values => (_readValues == null ? _values.Current : _values.Get(_readValues)) ?? NoValues;
}
