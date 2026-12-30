namespace Axlis.ORM.GraphQL.Queries;

/// <summary>Builds the variables that the item queries share.</summary>
internal static class QueryVariables
{
    /// <summary>The ID format to ask for. The queries have always sent an empty one.</summary>
    public const string IdFormat = "";

    /// <summary>Returns the variables that every item query needs, except the path.</summary>
    /// <param name="language">The language of the item.</param>
    public static Dictionary<string, object?> ForItem(string language) => new()
    {
        ["language"] = language,
        ["idFormat"] = IdFormat
    };

    /// <summary>Returns the variables that every query for a single item needs.</summary>
    /// <param name="language">The language of the item.</param>
    /// <param name="idOrPath">The ID or path of the item.</param>
    public static Dictionary<string, object?> ForItem(string language, string idOrPath)
    {
        var variables = ForItem(language);
        variables["path"] = idOrPath;
        return variables;
    }

    /// <summary>Adds the variables of the queries that load children.</summary>
    /// <param name="variables">The variables to add to.</param>
    /// <param name="pageSizes">The page sizes.</param>
    public static Dictionary<string, object?> AddPageSizes(
        this Dictionary<string, object?> variables,
        ChildPageSizes pageSizes)
    {
        variables["childrenFirst"] = pageSizes.Children;
        variables["nestedChildrenFirst"] = pageSizes.NestedChildren;
        return variables;
    }
}
