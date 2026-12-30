namespace Axlis.ORM.Core;

/// <summary>Extension methods for model objects.</summary>
public static class ExtendedItemExtensions
{
    /// <summary>
    /// Whether the template of the item is the one in <c>[SitecoreTemplate]</c> of <typeparamref name="T"/>, or
    /// inherits from it. <c>Axes.GetChildren&lt;T&gt;</c> uses the same rule. A class without the attribute accepts
    /// every item. The base templates are loaded if they are needed and not known yet.
    /// </summary>
    /// <typeparam name="T">The model class.</typeparam>
    /// <param name="item">The item, as any model class.</param>
    /// <returns><c>false</c> also if the base templates could not be loaded, or if there is no item.</returns>
    public static bool IsOfTemplate<T>(this IExtendedItem? item) where T : class, IExtendedItem
        => item?.InnerItem is Item inner
            && TemplateFilter<T>.Find([inner], ExtendedItem.GetLoader(inner)) is { Count: 1 };
}
