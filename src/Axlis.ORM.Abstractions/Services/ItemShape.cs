namespace Axlis.ORM.Services;

/// <summary>How much of an item to fetch.</summary>
public enum ItemShape
{
    /// <summary>The item and its fields, without parent or children.</summary>
    Flat,

    /// <summary>The item with its fields, parent and children.</summary>
    Full
}
