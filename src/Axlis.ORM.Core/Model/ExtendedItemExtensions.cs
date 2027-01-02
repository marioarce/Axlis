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

    /// <summary>
    /// Reads the item of a model as a model of <typeparamref name="T"/>, such as the model of one of its base
    /// templates. The new model has the same inner item, so nothing is read again, except base templates that are
    /// not known yet. A value that was set on a model in memory stays on that model.
    /// </summary>
    /// <example>
    /// <code>
    /// var title = page.As&lt;BaseTitle&gt;();
    /// </code>
    /// </example>
    /// <typeparam name="T">The model class, or <see cref="IExtendedItem"/>.</typeparam>
    /// <param name="item">The item, as any model class.</param>
    /// <returns>
    /// A new model, or <c>null</c> when <see cref="IsOfTemplate{T}"/> is <c>false</c>: the item has neither the
    /// template of <typeparamref name="T"/> nor one of its base templates, there is no item, or the base templates
    /// could not be loaded.
    /// </returns>
    public static T? As<T>(this IExtendedItem? item) where T : class, IExtendedItem
        => item?.InnerItem is Item inner && item.IsOfTemplate<T>() ? AxesAdapter.CreateModel<T>(inner) : null;
}
