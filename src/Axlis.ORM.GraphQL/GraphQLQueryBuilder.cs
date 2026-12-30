using System.Globalization;
using System.Text;
using Axlis.ORM.GraphQL.Queries;
using Axlis.ORM.Services;
using Axlis.ORM.Transport;

namespace Axlis.ORM.GraphQL;

/// <summary>
/// Builds batch GraphQL queries that fetch multiple Sitecore items in a single HTTP request.
/// Uses GraphQL field aliases (<c>item0</c>, <c>item1</c>, …) so the server returns
/// all results in one <c>data</c> envelope.
/// </summary>
public static class GraphQLQueryBuilder
{
    /// <summary>
    /// Builds a batch GraphQL request to fetch multiple items by their paths or IDs. Every path is a
    /// variable (<c>$path0</c>, <c>$path1</c>, …), and so are the language and the page sizes. Flat items
    /// have no page sizes, because they have no children.
    /// </summary>
    /// <param name="paths">Collection of paths or IDs to fetch, at least one.</param>
    /// <param name="language">The language of the items.</param>
    /// <param name="shape">How much of the items to fetch.</param>
    /// <returns>The request, and a dictionary mapping each alias (e.g. <c>item0</c>) back to its original path.</returns>
    internal static (GraphQLTransportRequest Request, Dictionary<string, string> AliasToPath) BuildBatchRequest(
        IReadOnlyList<string> paths,
        string language,
        ItemShape shape = ItemShape.Full)
    {
        var aliasToPath = new Dictionary<string, string>(paths.Count, StringComparer.OrdinalIgnoreCase);
        var variables = QueryVariables.ForItem(language);
        var pageSizes = string.Empty;
        if (shape == ItemShape.Full)
        {
            variables.AddPageSizes(ChildPageSizes.ForItems(paths.Count));
            pageSizes = ", $childrenFirst: Int, $nestedChildrenFirst: Int";
        }

        var declarations = new StringBuilder();
        var items = new StringBuilder();

        for (var i = 0; i < paths.Count; i++)
        {
            aliasToPath[$"item{i}"] = paths[i];
            variables[$"path{i}"] = paths[i];
            declarations.Append($"$path{i}: String!, ");
            items.AppendLine($"  item{i}: item(path: $path{i}, language: $language) {{");
            items.AppendLine("    ...ItemData");
            items.AppendLine("  }");
        }

        var query = new StringBuilder()
            .AppendLine($"query GetItemsByPaths({declarations}$language: String!, $idFormat: String{pageSizes}) {{")
            .Append(items)
            .AppendLine("}")
            .AppendLine()
            .Append(GetItemDataFragments(shape == ItemShape.Full ? GetItemByPathQuery.Query : GetItemFlatQuery.Query));

        return (new GraphQLTransportRequest { Query = query.ToString(), Variables = variables }, aliasToPath);
    }

    /// <summary>
    /// Builds a batch GraphQL query to fetch multiple items by their paths or IDs, in the language <c>en</c>.
    /// The query has only literals and no variables. Axlis itself does not use it anymore.
    /// </summary>
    /// <param name="paths">Collection of paths or IDs to fetch.</param>
    /// <returns>
    /// A tuple containing:
    /// <list type="bullet">
    ///   <item><description><c>Query</c> — the complete GraphQL query string, or <see cref="string.Empty"/> when <paramref name="paths"/> is empty.</description></item>
    ///   <item><description><c>AliasToPath</c> — dictionary mapping each alias (e.g. <c>item0</c>) back to its original path.</description></item>
    /// </list>
    /// </returns>
    public static (string Query, Dictionary<string, string> AliasToPath) BuildBatchQuery(IEnumerable<string> paths)
    {
        var pathList = paths?.ToList() ?? new List<string>();

        if (pathList.Count == 0)
        {
            return (string.Empty, new Dictionary<string, string>());
        }

        var aliasToPath = new Dictionary<string, string>(pathList.Count, StringComparer.OrdinalIgnoreCase);
        var queryBuilder = new StringBuilder();

        queryBuilder.AppendLine("query GetItemsByPaths {");

        for (var i = 0; i < pathList.Count; i++)
        {
            var alias = $"item{i}";
            var path = pathList[i];
            aliasToPath[alias] = path;

            var escapedPath = EscapeGraphQLString(path);
            queryBuilder.AppendLine($"  {alias}: item(path: \"{escapedPath}\", language: \"en\") {{");
            queryBuilder.AppendLine("    ...ItemData");
            queryBuilder.AppendLine("  }");
        }

        queryBuilder.AppendLine("}");
        queryBuilder.AppendLine();
        queryBuilder.Append(GetItemDataFragmentsWithLiterals(ChildPageSizes.ForItems(pathList.Count)));

        return (queryBuilder.ToString(), aliasToPath);
    }

    /// <summary>
    /// Escapes characters that are not allowed inside a GraphQL string literal.
    /// </summary>
    private static string EscapeGraphQLString(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");
    }

    /// <summary>
    /// Extracts the reusable fragment definitions from the query for a single item
    /// so the batch query can share the same field selection sets.
    /// </summary>
    private static string GetItemDataFragments(string fullQuery)
    {
        var fragmentStart = fullQuery.IndexOf("fragment ItemData", StringComparison.Ordinal);
        return fragmentStart >= 0 ? fullQuery[fragmentStart..] : string.Empty;
    }

    private static string GetItemDataFragmentsWithLiterals(ChildPageSizes pageSizes)
        => GetItemDataFragments(GetItemByPathQuery.Query)
            .Replace("$idFormat", $"\"{QueryVariables.IdFormat}\"")
            .Replace("$childrenFirst", pageSizes.Children.ToString(CultureInfo.InvariantCulture))
            .Replace("$nestedChildrenFirst", pageSizes.NestedChildren.ToString(CultureInfo.InvariantCulture));
}
