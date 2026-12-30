namespace Axlis.ORM.Services;

/// <summary>
/// Asks an <see cref="IItemSource"/> for an item. Parts that are not set mean "the current one of the source".
/// </summary>
public sealed class ItemRequest
{
    /// <summary>Initializes a new instance of <see cref="ItemRequest"/>.</summary>
    /// <param name="idOrPath">The item ID (any GUID format) or Sitecore path.</param>
    public ItemRequest(string idOrPath)
        => IdOrPath = idOrPath ?? throw new ArgumentNullException(nameof(idOrPath));

    /// <summary>Gets the item ID or Sitecore path.</summary>
    public string IdOrPath { get; }

    /// <summary>Gets the language, for example <c>da-DK</c>, or <c>null</c> for the current language of the source.</summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets the site name, or <c>null</c> for the current site of the source. An empty text means no site, which is the
    /// default endpoint for the GraphQL source.
    /// </summary>
    public string? Site { get; init; }

    /// <summary>Gets the database name, or <c>null</c> for the current database of the source.</summary>
    public string? Database { get; init; }

    /// <summary>Gets the item version, or <c>null</c> for the latest one.</summary>
    public int? Version { get; init; }

    /// <summary>Gets how much of the item to fetch. Default: <see cref="ItemShape.Full"/>.</summary>
    public ItemShape Shape { get; init; } = ItemShape.Full;
}
