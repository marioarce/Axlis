using System.Text;
using System.Text.Json;
using Axlis.ORM.Transport;

namespace Axlis.ORM.GraphQL.Queries;

/// <summary>
/// The query for the base templates of several items. An endpoint gives the direct base templates of a template, so
/// the query is nested. It goes through items, because templates are usually not published as items.
/// </summary>
internal static class BaseTemplatesQuery
{
    /// <summary>The most items in one request.</summary>
    public const int MaxItemsPerRequest = 10;

    /// <summary>How many levels of base templates are asked for.</summary>
    public const int Levels = 6;

    private const string BaseTemplates = "baseTemplates";

    /// <summary>Builds the request.</summary>
    /// <param name="idsOrPaths">The IDs or paths of the items, at least one.</param>
    /// <param name="language">The language of the items.</param>
    public static GraphQLTransportRequest Build(IReadOnlyList<string> idsOrPaths, string language)
    {
        var variables = QueryVariables.ForItem(language);
        var query = new StringBuilder("query GetBaseTemplates($language: String!, $idFormat: String");
        for (var i = 0; i < idsOrPaths.Count; i++)
        {
            variables[$"path{i}"] = idsOrPaths[i];
            query.Append($", $path{i}: String!");
        }

        query.AppendLine(") {");
        var nested = string.Concat(Enumerable.Repeat($" {BaseTemplates} {{ id(format: $idFormat)", Levels))
            + string.Concat(Enumerable.Repeat(" }", Levels));
        for (var i = 0; i < idsOrPaths.Count; i++)
        {
            query.AppendLine($"  item{i}: item(path: $path{i}, language: $language) {{ template {{{nested} }} }}");
        }

        return new GraphQLTransportRequest { Query = query.AppendLine("}").ToString(), Variables = variables };
    }

    /// <summary>Reads the base templates of one item.</summary>
    /// <param name="item">The item in the response.</param>
    /// <returns>The IDs, and whether there may be more below the last level.</returns>
    public static (IReadOnlyCollection<string> Ids, bool IsCut) Read(JsonElement item)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var level = item.TryGetProperty("template", out var template) ? ReadBases(template) : [];
        for (var number = 1; number <= Levels && level.Count > 0; number++)
        {
            var next = new List<JsonElement>();
            var hasNew = false;
            foreach (var entry in level)
            {
                if (entry.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } text)
                {
                    hasNew |= ids.Add(text);
                }

                next.AddRange(ReadBases(entry));
            }

            // The base templates of a template that was also found higher up are known.
            if (number == Levels && hasNew)
            {
                return (ids, true);
            }

            level = next;
        }

        return (ids, false);
    }

    private static List<JsonElement> ReadBases(JsonElement template)
        => template.ValueKind == JsonValueKind.Object
            && template.TryGetProperty(BaseTemplates, out var bases)
            && bases.ValueKind == JsonValueKind.Array
                ? bases.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.Object).ToList()
                : [];
}
