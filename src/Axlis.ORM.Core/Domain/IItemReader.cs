namespace Axlis.ORM.Core;

/// <summary>
/// Reads the parts of one item when they are needed. For item sources that have the item at hand, such as the
/// Sitecore API. See <see cref="Item(IItemReader)"/>.
/// </summary>
/// <remarks>
/// The item reads <see cref="Id"/>, <see cref="Name"/> and <see cref="Version"/> when it is made, so they must be
/// cheap. It reads everything else on first use and keeps it. Members can be called from any thread, and from
/// several at once.
/// </remarks>
public interface IItemReader
{
    /// <summary>Gets the item ID.</summary>
    string Id { get; }

    /// <summary>Gets the item name.</summary>
    string Name { get; }

    /// <summary>Gets the version number.</summary>
    int Version { get; }

    /// <summary>Gets the display name.</summary>
    string? DisplayName { get; }

    /// <summary>Gets the full Sitecore path.</summary>
    string? Path { get; }

    /// <summary>Gets the address of the item.</summary>
    string? Url { get; }

    /// <summary>Gets a value indicating whether the item has children.</summary>
    bool HasChildren { get; }

    /// <summary>Gets the template.</summary>
    IItemTemplate? Template { get; }

    /// <summary>Reads one field.</summary>
    /// <param name="name">The field name (case-insensitive).</param>
    /// <returns>The field, or <c>null</c> if the item has no field with that name.</returns>
    ItemTemplateField? FindField(string name);

    /// <summary>Reads all fields.</summary>
    IReadOnlyList<ItemTemplateField> ReadFields();

    /// <summary>Reads the parent.</summary>
    /// <returns>The parent, or <c>null</c> if there is none that can be read.</returns>
    Item? ReadParent();

    /// <summary>Reads all children, in the order of the source.</summary>
    IReadOnlyList<Item> ReadChildren();
}
