namespace Axlis.ORM.Core;

/// <summary>
/// The values of a field other than its raw text. A source sets the ones that the field type has. The meaning of
/// each value is described at the property of <see cref="ItemTemplateField"/> with the same name.
/// </summary>
public sealed class ItemFieldValues
{
    /// <summary>Gets the text for the reader, if it is not the same as the raw text.</summary>
    public string? ResolvedValue { get; init; }

    /// <summary>Gets the boolean value.</summary>
    public bool? BoolValue { get; init; }

    /// <summary>Gets the number value.</summary>
    public double? NumberValue { get; init; }

    /// <summary>Gets the date value as Unix ms.</summary>
    public long? DateValue { get; init; }

    /// <summary>Gets the image description / alt text.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the file extension.</summary>
    public string? Extension { get; init; }

    /// <summary>Gets the image keywords.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the image height in pixels.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the image width in pixels.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the file size in bytes.</summary>
    public int? Size { get; init; }

    /// <summary>Gets the image or file source URL.</summary>
    public string? Src { get; init; }

    /// <summary>Gets the title attribute of an image or link.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the link type.</summary>
    public string? LinkType { get; init; }

    /// <summary>Gets the link display text.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the link target attribute.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the anchor of a link, without the leading #.</summary>
    public string? Anchor { get; init; }

    /// <summary>Gets the CSS class of a link.</summary>
    public string? CssClass { get; init; }

    /// <summary>Gets the query text of a link, without the leading question mark.</summary>
    public string? QueryString { get; init; }

    /// <summary>Gets the count of referenced items.</summary>
    public int? Count { get; init; }

    /// <summary>Gets the referenced item IDs of a field with several items.</summary>
    public IReadOnlyList<string?>? TargetIds { get; init; }

    /// <summary>Gets the referenced item ID of a field with one item.</summary>
    public string? TargetId { get; init; }
}
