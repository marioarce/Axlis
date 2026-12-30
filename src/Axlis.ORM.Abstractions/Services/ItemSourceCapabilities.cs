namespace Axlis.ORM.Services;

/// <summary>The optional parts of an <see cref="ItemRequest"/> that an <see cref="IItemSource"/> supports.</summary>
[Flags]
public enum ItemSourceCapabilities
{
    /// <summary>Only the ID or path, and the shape.</summary>
    None = 0,

    /// <summary><see cref="ItemRequest.Language"/>.</summary>
    Language = 1,

    /// <summary><see cref="ItemRequest.Site"/>.</summary>
    Site = 2,

    /// <summary><see cref="ItemRequest.Database"/>.</summary>
    Database = 4,

    /// <summary><see cref="ItemRequest.Version"/>.</summary>
    Version = 8
}
