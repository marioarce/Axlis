namespace Axlis.ORM.Contracts;

/// <summary>
/// The content that the checks read. Only <see cref="Item"/> is required. A check whose setting is empty is skipped.
/// All items must exist already, because the checks never write.
/// </summary>
public sealed class ContractSettings
{
    /// <summary>Gets or sets the path of an item with a parent and children. The fields below belong to it.</summary>
    public string Item { get; set; } = string.Empty;

    /// <summary>Gets or sets the path of an item without children.</summary>
    public string? ItemWithoutChildren { get; set; }

    /// <summary>Gets or sets the language of the requests. Empty means the current language of the source.</summary>
    public string? Language { get; set; }

    /// <summary>Gets or sets the site of the requests. Empty means the current site of the source.</summary>
    public string? Site { get; set; }

    /// <summary>Gets or sets the database of the requests. Empty means the current database of the source.</summary>
    public string? Database { get; set; }

    /// <summary>Gets or sets another language of the item, in which <see cref="TextField"/> has another value.</summary>
    public string? SecondLanguage { get; set; }

    /// <summary>Gets or sets a language in which the item has no version, and no fallback.</summary>
    public string? LanguageWithoutVersion { get; set; }

    /// <summary>Gets or sets another site that has the same item, in which <see cref="TextField"/> has another value.</summary>
    public string? SecondSite { get; set; }

    /// <summary>Gets or sets the name of a text field with a value.</summary>
    public string? TextField { get; set; }

    /// <summary>Gets or sets the name of a rich text field. Its text should have a link to another item.</summary>
    public string? RichTextField { get; set; }

    /// <summary>Gets or sets the name of a checkbox that is checked.</summary>
    public string? CheckboxField { get; set; }

    /// <summary>Gets or sets the name of a number field with a value.</summary>
    public string? NumberField { get; set; }

    /// <summary>Gets or sets the name of a date field with a value.</summary>
    public string? DateField { get; set; }

    /// <summary>Gets or sets the name of an image field with an image that has an alternative text.</summary>
    public string? ImageField { get; set; }

    /// <summary>Gets or sets the name of a link field with a link to another item.</summary>
    public string? InternalLinkField { get; set; }

    /// <summary>Gets or sets the name of a link field with a link to another site.</summary>
    public string? ExternalLinkField { get; set; }

    /// <summary>Gets or sets the name of a field with at least two target items that exist.</summary>
    public string? MultilistField { get; set; }

    /// <summary>Gets or sets the name of a field with one target item that exists.</summary>
    public string? ReferenceField { get; set; }

    /// <summary>
    /// Gets or sets the values that fields must have, by field name. Use the same ones for two sources to compare them. The
    /// README says how each kind of field is written.
    /// </summary>
    public Dictionary<string, string> Expected { get; set; } = [];
}
