using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Axlis.ORM.GraphQL.Queries;

namespace Axlis.ORM.GraphQL.Tests.Contract;

/// <summary>
/// Answers the queries of <see cref="SitecoreService"/> from a small, made-up content tree, in the format of a GraphQL
/// endpoint. It reads the variables of a request and not the query text, so it does not prove that an endpoint accepts
/// the query.
/// </summary>
internal sealed class SampleEndpoint : HttpMessageHandler
{
    public const string RootPath = "/sitecore/content/Sample/Home";

    /// <summary>The host of a second site, which has the same items with another title.</summary>
    public const string SecondHost = "second.example.com";

    private const int ChildCount = 120;

    // What the queries ask for. Lists of targets have no format in the queries, so here they have another one.
    private const string IdFormat = QueryVariables.IdFormat;

    private const string StandardTemplate = "1930bbeb-7805-471a-a3be-4858ac7cf696";

    private static readonly Guid Template = CreateId(9000);

    private readonly List<SampleItem> _items = CreateItems();

    /// <summary>Changes the value of a field before it is sent, to make a wrong answer.</summary>
    public Action<Dictionary<string, object?>>? ChangeField { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var variables = body.RootElement.GetProperty("variables");
        var titlePrefix = request.RequestUri!.Host == SecondHost ? "Second " : string.Empty;
        var data = variables.EnumerateObject()
            .Where(variable => variable.Name.StartsWith("path", StringComparison.Ordinal))
            .ToDictionary(variable => $"item{variable.Name[4..]}", variable => Find(variable.Value.GetString()!, variables, titlePrefix));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { data }), Encoding.UTF8, "application/json")
        };
    }

    private Dictionary<string, object?>? Find(string idOrPath, JsonElement variables, string titlePrefix)
    {
        var language = variables.GetProperty("language").GetString()!;
        var isId = Guid.TryParse(idOrPath, out var id);
        var item = _items.Find(item => isId ? item.Id == id : item.Path.Equals(idOrPath, StringComparison.OrdinalIgnoreCase));
        if (item == null || !item.Titles.ContainsKey(language))
        {
            return null;
        }

        // Only the requested item gets the title of its site, not its parent and children.
        var isFull = variables.TryGetProperty("childrenFirst", out var childrenFirst);
        var result = Write(item, language, withTargets: true);
        var title = ((List<Dictionary<string, object?>>)result["fields"]!)[0];
        title["value"] = title["value"] is string text ? titlePrefix + text : null;
        if (isFull)
        {
            var parent = GetParent(item);
            result["parent"] = parent == null ? null : Write(parent, language, withTargets: true);
            result["children"] = WriteChildren(
                item,
                language,
                childrenFirst.GetInt32(),
                variables.TryGetProperty("after", out var after) ? after.GetString() : null,
                variables.GetProperty("nestedChildrenFirst").GetInt32());
        }

        return result;
    }

    private SampleItem? GetParent(SampleItem item)
        => _items.Find(other => other.Path == item.Path[..item.Path.LastIndexOf('/')]);

    private object WriteChildren(SampleItem item, string language, int first, string? after, int nestedFirst)
    {
        var all = _items.Where(other => GetParent(other) == item).ToList();
        var start = after == null ? 0 : int.Parse(after, CultureInfo.InvariantCulture);
        var end = Math.Min(start + first, all.Count);
        return new
        {
            total = all.Count,
            pageInfo = new { hasNext = end < all.Count, endCursor = end.ToString(CultureInfo.InvariantCulture) },
            results = all[start..end].Select(child =>
            {
                var result = Write(child, language, withTargets: nestedFirst > 0);
                if (nestedFirst > 0)
                {
                    result["children"] = WriteChildren(child, language, nestedFirst, null, 0);
                }

                return result;
            })
        };
    }

    private Dictionary<string, object?> Write(SampleItem item, string language, bool withTargets) => new()
    {
        ["__typename"] = "SamplePage",
        ["id"] = item.Id.ToString(IdFormat),
        ["name"] = item.Name,
        ["displayName"] = item.Name,
        ["path"] = item.Path,
        ["version"] = 1,
        ["hasChildren"] = _items.Exists(other => GetParent(other) == item),
        ["template"] = new
        {
            id = Template.ToString(IdFormat),
            name = "Sample Page",
            baseTemplates = new[]
            {
                new { id = CreateId(9001).ToString(IdFormat), baseTemplates = new[] { new { id = StandardTemplate } } }
            }
        },
        ["fields"] = WriteFields(item, language, withTargets)
    };

    private List<Dictionary<string, object?>> WriteFields(SampleItem item, string language, bool withTargets)
    {
        var fields = new List<Dictionary<string, object?>> { Field("TextField", "Title", item.Titles.GetValueOrDefault(language)) };
        if (item.Path == RootPath)
        {
            var targets = _items.Where(other => GetParent(other) == item).Take(2).ToList();
            var ids = targets.ConvertAll(target => target.Id.ToString("N").ToUpperInvariant());
            fields.AddRange(
            [
                Field("RichTextField", "Text", "<p>Read <a href=\"/news\">the news</a>.</p>"),
                Field("CheckboxField", "Show In Menu", "1", ("boolValue", true)),
                Field("NumberField", "Price", "12.5", ("numberValue", 12.5)),
                Field("DateField", "Published", "20261230T120000Z"),
                Field("ImageField", "Image", "<image mediaid=\"{0}\" />", ("src", "https://media.example.com/logo.png"), ("description", "Logo")),
                Field("LinkField", "Contact", "/contact", ("linkType", "internal"), ("text", "Contact us"),
                    ("targetItem", withTargets ? Write(targets[0], language, false) : null)),
                Field("LinkField", "Partner", "https://www.example.com/", ("linkType", "external"), ("text", "Partner")),
                Field("MultilistField", "Related", string.Join('|', ids), ("count", 2), ("targetIds", ids),
                    ("targetItems", withTargets ? targets.ConvertAll(target => Write(target, language, false)) : null)),
                Field("LookupField", "Category", ids[1], ("targetId", ids[1]),
                    ("targetItem", withTargets ? Write(targets[1], language, false) : null)),
            ]);
        }

        if (ChangeField != null)
        {
            fields.ForEach(ChangeField);
        }

        return fields;
    }

    private static Dictionary<string, object?> Field(
        string type, string name, string? value, params (string Name, object? Value)[] values)
    {
        var field = new Dictionary<string, object?>
        {
            ["__typename"] = type,
            ["id"] = CreateId((name.Length * 1000) + name[0]).ToString(IdFormat),
            ["name"] = name,
            ["value"] = value
        };
        foreach (var (key, content) in values)
        {
            field[key] = content;
        }

        return field;
    }

    private static List<SampleItem> CreateItems()
    {
        string[] paths = ["/sitecore/content/Sample", RootPath, .. Enumerable.Range(1, ChildCount).Select(number => $"{RootPath}/Page {number}")];
        return paths.Select((path, index) => new SampleItem(CreateId(index + 1), path)).ToList();
    }

    private static Guid CreateId(int number) => new(number, 0, 0, new byte[8]);

    private sealed record SampleItem(Guid Id, string Path)
    {
        public string Name => Path[(Path.LastIndexOf('/') + 1)..];

        // The language names are not case-sensitive. No item has a version in German.
        public Dictionary<string, string> Titles { get; } = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Welcome",
            ["da-DK"] = "Velkommen"
        };
    }
}
