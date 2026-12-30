namespace Axlis.ORM.Core;

/// <summary>
/// Optional addition to <see cref="IItemLazyLoader"/> for loaders that can find the base templates of items.
/// <see cref="AxesAdapter"/> uses it to tell whether an item is of the template of a model class.
/// </summary>
public interface IBaseTemplateLoader
{
    /// <summary>
    /// Makes the base templates of these items known, with <see cref="ItemTemplate.SetBaseTemplateIds"/>. Many of the
    /// items can have the same template.
    /// </summary>
    /// <param name="items">Items whose <see cref="ItemTemplate.BaseTemplateIds"/> are not known.</param>
    /// <returns>
    /// <c>false</c> if that failed. The loader has reported the reason. A loader whose source cannot tell the base
    /// templates returns <c>true</c> and leaves them unknown.
    /// </returns>
    bool TryLoadBaseTemplates(IReadOnlyCollection<Item> items);
}
