using System.Reflection;
using Axlis.ORM.Attributes;

namespace Axlis.ORM.Core;

/// <summary>
/// Decides which items are of the template of a model class: the ones whose template is the one in its
/// <see cref="SitecoreTemplateAttribute"/>, or inherits from it.
/// </summary>
/// <typeparam name="T">The model class. Without the attribute it accepts every item.</typeparam>
internal static class TemplateFilter<T> where T : class, IExtendedItem
{
    // Read once for each class.
    private static readonly string? TemplateId = typeof(T).GetCustomAttribute<SitecoreTemplateAttribute>(inherit: false)?.TemplateId;

    /// <summary>Finds the items of the template.</summary>
    /// <param name="items">The items.</param>
    /// <param name="loader">Finds base templates that are not known, once for all items.</param>
    /// <returns>The matching items, or <c>null</c> if base templates could not be loaded.</returns>
    public static IReadOnlyList<Item>? Find(IReadOnlyList<Item> items, IItemLazyLoader? loader)
    {
        if (string.IsNullOrEmpty(TemplateId))
        {
            return items;
        }

        var matches = items.Select(IsMatch).ToList();
        var unknown = items.Where((item, index) => matches[index] == null && CanBeSettled(item)).ToList();
        if (unknown.Count > 0 && loader is IBaseTemplateLoader templateLoader)
        {
            if (!templateLoader.TryLoadBaseTemplates(unknown))
            {
                return null;
            }

            matches = items.Select(IsMatch).ToList();
        }

        // What nobody can tell counts as a match. Items that disappear without a word are harder to notice.
        return items.Where((_, index) => matches[index] != false).ToList();
    }

    private static bool? IsMatch(Item item)
    {
        if (item.Template is not { TemplateId: { } itemTemplateId } template)
        {
            return null;
        }

        if (ItemTemplate.AreSameId(itemTemplateId, TemplateId))
        {
            return true;
        }

        return CanBeSettled(item)
            ? ((ItemTemplate)template).BaseTemplateIds?.Any(id => ItemTemplate.AreSameId(id, TemplateId))
            : null;
    }

    /// <summary>
    /// Whether the base templates of the item can answer the question. The attribute may have a name instead of an ID,
    /// and that says nothing about a template with an ID.
    /// </summary>
    private static bool CanBeSettled(Item item)
        => item.Template is ItemTemplate { TemplateId: { } itemTemplateId } && (IsGuid(TemplateId) || !IsGuid(itemTemplateId));

    private static bool IsGuid(string? id) => Guid.TryParse(ItemTemplate.NormalizeGuid(id), out _);
}
