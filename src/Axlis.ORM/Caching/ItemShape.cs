namespace Axlis.ORM.Caching;

/// <summary>How much of an item a fetch returns.</summary>
internal enum ItemShape
{
    /// <summary>The item and its fields, without parent or children.</summary>
    Flat,

    /// <summary>The item with its fields, parent and children.</summary>
    Full
}
