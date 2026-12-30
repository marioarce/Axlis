using Axlis.ORM.Core.GraphQL;

namespace Axlis.ORM.Core;

/// <summary>
/// Converts <see cref="GraphQLItemData"/> trees into <see cref="Item"/> domain objects.
/// Ends real cycles by tracking the data objects that are being converted on the current branch.
/// The same item can appear any number of times in a response, and every occurrence is converted.
/// Cache integration is handled externally (by <c>SitecoreService</c> in <c>Axlis.ORM.GraphQL</c>).
/// </summary>
public static class ItemConverter
{
    private const int InitialDepth = 1;
    private const string LinkTypename = "LinkField";

    /// <summary>
    /// Converts a top-level <see cref="GraphQLItemData"/> to a domain <see cref="Item"/>.
    /// </summary>
    /// <param name="itemData">The GraphQL item data to convert.</param>
    /// <returns>The converted <see cref="Item"/>, or <c>null</c> if <paramref name="itemData"/> is <c>null</c>.</returns>
    public static Item? ToItem(GraphQLItemData? itemData)
        => ToItem(itemData, new HashSet<GraphQLItemData>(), InitialDepth);

    /// <summary>
    /// Converts a list of ancestor <see cref="GraphQLItemData"/> to a list of <see cref="Item"/> objects.
    /// </summary>
    public static List<Item>? ToAncestorItems(List<GraphQLItemData>? ancestors)
    {
        if (ancestors == null || ancestors.Count == 0)
        {
            return null;
        }

        return ancestors
            .Where(a => a != null)
            .Select(a => ToItem(a)!)
            .Where(i => i != null)
            .ToList();
    }

    internal static Item? ToItem(
        GraphQLItemData? itemData,
        HashSet<GraphQLItemData> activeItems,
        int currentDepth)
    {
        if (itemData == null)
        {
            return null;
        }

        // Cycle guard. It compares object instances, not item IDs: a response can repeat an item
        // (two fields with the same target, the parent of each child), and those are not cycles.
        if (!activeItems.Add(itemData))
        {
            return null;
        }

        try
        {
            return ConvertItem(itemData, activeItems, currentDepth);
        }
        finally
        {
            // Only the current branch counts, so a sibling branch can convert this object again.
            activeItems.Remove(itemData);
        }
    }

    private static Item ConvertItem(
        GraphQLItemData itemData,
        HashSet<GraphQLItemData> activeItems,
        int currentDepth)
    {
        // Template
        ItemTemplate? template = null;
        if (itemData.Template != null)
        {
            template = new ItemTemplate(itemData.Template.Id, itemData.Template.Name);
        }

        // Fields
        var fields = ConvertFields(itemData.Fields, activeItems, currentDepth);

        // Parent (goes up — depth does not increase)
        var parent = ToItem(itemData.Parent, activeItems, currentDepth);

        // Children (go down — depth increases)
        List<Item>? children = null;
        int? childrenTotalCount = null;

        if (itemData.Children?.Results != null)
        {
            children = itemData.Children.Results
                .Where(c => c != null)
                .Select(c => ToItem(c, activeItems, currentDepth + 1)!)
                .Where(c => c != null)
                .ToList();

            childrenTotalCount = itemData.Children.Total;
        }

        var item = new Item(
            itemData.Id,
            itemData.Path ?? string.Empty,
            itemData.Name,
            itemData.DisplayName,
            itemData.Version,
            itemData.HasChildren,
            template,
            parent,
            fields,
            children,
            childrenTotalCount);

        if (itemData.Children?.PageInfo is { } pageInfo)
        {
            // The total can include children that the source does not return. The last page is the end.
            item.SetChildrenData(
                children?.AsReadOnly(),
                pageInfo.HasNext ? childrenTotalCount : children?.Count,
                pageInfo.EndCursor);
        }

        // The parent copy inside each child is shallow: its reference fields have no targets. A parent
        // that is present is never loaded again, so every child gets this item, the most complete copy.
        if (children != null)
        {
            foreach (var child in children)
            {
                child.SetParent(item);
            }
        }

        return item;
    }

    private static List<ItemTemplateField>? ConvertFields(
        List<GraphQLFieldData>? fields,
        HashSet<GraphQLItemData> activeItems,
        int currentDepth)
    {
        if (fields == null || fields.Count == 0)
        {
            return null;
        }

        var result = new List<ItemTemplateField>(fields.Count);
        foreach (var fieldData in fields)
        {
            if (fieldData == null) continue;
            result.Add(ConvertField(fieldData, activeItems, currentDepth));
        }

        return result.Count > 0 ? result : null;
    }

    private static ItemTemplateField ConvertField(
        GraphQLFieldData fieldData,
        HashSet<GraphQLItemData> activeItems,
        int currentDepth)
    {
        var targetItems = fieldData.TargetItems?
            .Where(ti => ti != null)
            .Select(ti => ToItem(ti, activeItems, currentDepth + 1)!)
            .Where(i => i != null)
            .ToList()
            .AsReadOnly();

        var targetItem = fieldData.TargetItem != null
            ? ToItem(fieldData.TargetItem, activeItems, currentDepth + 1)
            : null;

        if (fieldData.Typename == LinkTypename)
        {
            return new ItemTemplateField(fieldData, GraphQLLinkValues.Read(fieldData), targetItem);
        }

        return new ItemTemplateField(
            id: fieldData.Id,
            name: fieldData.Name ?? string.Empty,
            value: fieldData.Value,
            jsonElement: fieldData.JsonValue,
            typename: fieldData.Typename,
            boolValue: fieldData.BoolValue,
            numberValue: fieldData.NumberValue,
            dateValue: fieldData.DateValue,
            description: fieldData.Description,
            extension: fieldData.Extension,
            keywords: fieldData.Keywords,
            height: fieldData.Height,
            width: fieldData.Width,
            size: fieldData.Size,
            src: fieldData.Src,
            title: fieldData.Title,
            linkType: fieldData.LinkType,
            text: fieldData.Text,
            target: fieldData.Target,
            count: fieldData.Count,
            targetIds: fieldData.TargetIds?.AsReadOnly(),
            targetItems: targetItems,
            targetId: fieldData.TargetId,
            targetItem: targetItem,
            isTargetItemsLoaded: targetItems?.Count > 0,
            isTargetItemLoaded: targetItem != null);
    }
}
