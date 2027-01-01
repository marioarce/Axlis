namespace Axlis.Migration.Converting;

/// <summary>What a Sitecore field holds, as far as it matters for reading it.</summary>
internal enum FieldKind
{
    /// <summary>The catalog has no type for the field.</summary>
    Unknown,

    /// <summary>Text that people write.</summary>
    Text,

    /// <summary>Text with HTML. Sitecore replaces its internal links by addresses.</summary>
    RichText,

    /// <summary><c>1</c> or nothing.</summary>
    Checkbox,

    /// <summary>A number.</summary>
    Number,

    /// <summary>Names and values.</summary>
    NameValueList,

    /// <summary>The ID of one item.</summary>
    Reference,

    /// <summary>The IDs of several items.</summary>
    ReferenceList,

    /// <summary>Any other type. Only its stored text can be read.</summary>
    Other,
}

/// <summary>Sorts the field types of Sitecore.</summary>
internal static class FieldTypes
{
    // Droplist and Grouped Droplist are not here: they store the name of an item, not its ID.
    private static readonly Dictionary<string, FieldKind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Single-Line Text"] = FieldKind.Text,
        ["Multi-Line Text"] = FieldKind.Text,
        ["text"] = FieldKind.Text,
        ["memo"] = FieldKind.Text,
        ["Rich Text"] = FieldKind.RichText,
        ["html"] = FieldKind.RichText,
        ["Checkbox"] = FieldKind.Checkbox,
        ["Integer"] = FieldKind.Number,
        ["Number"] = FieldKind.Number,
        ["Name Value List"] = FieldKind.NameValueList,
        ["Name Lookup Value List"] = FieldKind.NameValueList,
        ["Droplink"] = FieldKind.Reference,
        ["Grouped Droplink"] = FieldKind.Reference,
        ["Droptree"] = FieldKind.Reference,
        ["lookup"] = FieldKind.Reference,
        ["reference"] = FieldKind.Reference,
        ["tree"] = FieldKind.Reference,
        ["Checklist"] = FieldKind.ReferenceList,
        ["Multilist"] = FieldKind.ReferenceList,
        ["Multilist with Search"] = FieldKind.ReferenceList,
        ["Treelist"] = FieldKind.ReferenceList,
        ["TreelistEx"] = FieldKind.ReferenceList,
        ["Treelist with Search"] = FieldKind.ReferenceList,
        ["tree list"] = FieldKind.ReferenceList,
    };

    // Their values have no kind of their own here, but Sitecore brings these types with it.
    private static readonly string[] OtherKnown =
    [
        "Date", "Datetime", "Image", "File", "General Link", "General Link with Search", "link", "Droplist", "Grouped Droplist",
    ];

    /// <summary>The field types that are known, sorted by name.</summary>
    public static IEnumerable<string> Known => Kinds.Keys.Concat(OtherKnown).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a field type is known, in any letter case.</summary>
    public static bool IsKnown(string? type)
        => type != null && (Kinds.ContainsKey(type.Trim()) || OtherKnown.Contains(type.Trim(), StringComparer.OrdinalIgnoreCase));

    /// <summary>Gets the kind of a field type, in any letter case.</summary>
    public static FieldKind GetKind(string type)
        => string.IsNullOrWhiteSpace(type) ? FieldKind.Unknown : Kinds.GetValueOrDefault(type.Trim(), FieldKind.Other);
}
