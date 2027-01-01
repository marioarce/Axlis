using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace Axlis.Migration.Snapshot;

/// <summary>Writes and reads snapshot files and reads mapping files. The same content always gives the same text.</summary>
public static class SnapshotJson
{
    private const int SchemaVersion = 1;

    public static string Write(SnapshotFile file)
    {
        var models = file.Models.OrderBy(model => model.Model, StringComparer.Ordinal).Select(model => (object?)Fields(
            ("model", model.Model),
            ("templateId", model.TemplateId.ToString("D")),
            ("items", model.Items.OrderBy(item => item.Id.ToString("D"), StringComparer.Ordinal).Select(ToJson).ToList())));
        var json = new StringBuilder();
        Append(
            json,
            Fields(
                ("schemaVersion", SchemaVersion),
                ("sitecore", file.Sitecore),
                ("glassMapper", file.GlassMapper),
                ("database", file.Database),
                ("language", file.Language),
                ("site", file.Site),
                ("models", models.ToList())),
            0);
        return json.Append('\n').ToString();
    }

    public static SnapshotFile Read(string json)
    {
        var root = Parse(json, "The earlier snapshot");
        if (!root.TryGetValue("schemaVersion", out var version) || !SchemaVersion.Equals(version))
        {
            throw new FormatException($"The earlier snapshot does not have schemaVersion {SchemaVersion}.");
        }

        var file = new SnapshotFile
        {
            Sitecore = Text(root, "sitecore"),
            GlassMapper = Text(root, "glassMapper"),
            Database = Text(root, "database"),
            Language = Text(root, "language"),
            Site = Text(root, "site"),
        };
        foreach (var entry in Entries(root, "models"))
        {
            var model = new SnapshotModel(Text(entry, "model"), new Guid(Text(entry, "templateId")));
            foreach (var item in Entries(entry, "items"))
            {
                model.Items.Add(new SnapshotItem(
                    new Guid(Text(item, "id")),
                    item.TryGetValue("path", out var path) ? path as string : null,
                    item.TryGetValue("properties", out var properties) ? ToProperties(properties) : null));
            }

            file.Models.Add(model);
        }

        return file;
    }

    /// <summary>
    /// Reads the models of <c>axlis-migration.json</c>. A model without a template comes with <c>null</c>, because it
    /// cannot be tested.
    /// </summary>
    public static IReadOnlyList<(string Model, Guid? TemplateId)> ReadMapping(string json)
        => Entries(Parse(json, "The mapping file"), "models")
            .Select(entry => (
                Text(entry, "model"),
                entry.TryGetValue("templateId", out var id) && Guid.TryParse(id as string, out var template) ? template : (Guid?)null))
            .OrderBy(entry => entry.Item1, StringComparer.Ordinal)
            .ToList();

    private static object ToJson(SnapshotItem item)
        => item.Properties == null
            ? Fields(("id", item.Id.ToString("D")), ("path", item.Path), ("missing", true))
            : Fields(("id", item.Id.ToString("D")), ("path", item.Path), ("properties", ToJson(item.Properties)));

    private static List<(string, object?)> ToJson(SortedDictionary<string, Node> properties)
        => properties.Select(property => (property.Key, (object?)ToJson(property.Value))).ToList();

    private static List<(string, object?)> ToJson(Node node)
        => node.IsCut ? Fields(("cut", true))
            : node.Error != null ? Fields(("error", node.Error))
            : node.Properties != null ? Fields(("object", ToJson(node.Properties)))
            : node.Elements != null ? Fields(("list", node.Elements.Select(element => (object?)ToJson(element)).ToList()))
            : Fields(("value", node.Text));

    private static List<(string, object?)> Fields(params (string, object?)[] fields) => fields.ToList();

    private static void Append(StringBuilder json, object? value, int indent)
    {
        switch (value)
        {
            case null:
                json.Append("null");
                break;
            case string text:
                AppendText(json, text);
                break;
            case bool flag:
                json.Append(flag ? "true" : "false");
                break;
            case int number:
                json.Append(number.ToString(CultureInfo.InvariantCulture));
                break;
            case List<(string, object?)> fields:
                AppendBlock(json, '{', '}', fields.Count, indent, index =>
                {
                    AppendText(json, fields[index].Item1);
                    json.Append(": ");
                    Append(json, fields[index].Item2, indent + 1);
                });
                break;
            default:
                var elements = ((IEnumerable<object?>)value).ToList();
                AppendBlock(json, '[', ']', elements.Count, indent, index => Append(json, elements[index], indent + 1));
                break;
        }
    }

    private static void AppendBlock(StringBuilder json, char open, char close, int count, int indent, Action<int> append)
    {
        json.Append(open);
        for (var index = 0; index < count; index++)
        {
            json.Append(index == 0 ? "\n" : ",\n").Append(' ', 2 * (indent + 1));
            append(index);
        }

        if (count > 0)
        {
            json.Append('\n').Append(' ', 2 * indent);
        }

        json.Append(close);
    }

    private static void AppendText(StringBuilder json, string text)
    {
        json.Append('"');
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                json.Append(character).Append(text[++index]);
            }
            else if (char.IsSurrogate(character))
            {
                // Half of a pair, such as from a text that was cut inside an emoji. JSON readers refuse it.
                json.Append('\uFFFD');
            }
            else if (character < ' ')
            {
                json.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                if (character is '"' or '\\')
                {
                    json.Append('\\');
                }

                json.Append(character);
            }
        }

        json.Append('"');
    }

    private static Dictionary<string, object?> Parse(string json, string what)
    {
        var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        try
        {
            return serializer.DeserializeObject(json.TrimStart('\uFEFF')) as Dictionary<string, object?>
                ?? throw new FormatException($"{what} is not a JSON object.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new FormatException($"{what} is not valid JSON. {ex.Message}", ex);
        }
    }

    private static string Text(Dictionary<string, object?> entry, string name)
        => entry.TryGetValue(name, out var value) && value is string text
            ? text
            : throw new FormatException($"A file has an entry without '{name}'.");

    private static IEnumerable<Dictionary<string, object?>> Entries(Dictionary<string, object?> entry, string name)
        => entry.TryGetValue(name, out var value) && value is object?[] entries
            ? entries.Cast<Dictionary<string, object?>>()
            : throw new FormatException($"A file has no list '{name}'.");

    private static SortedDictionary<string, Node> ToProperties(object? value)
    {
        var properties = new SortedDictionary<string, Node>(StringComparer.Ordinal);
        foreach (var property in (Dictionary<string, object?>)value!)
        {
            properties.Add(property.Key, ToNode((Dictionary<string, object?>)property.Value!));
        }

        return properties;
    }

    private static Node ToNode(Dictionary<string, object?> node)
        => node.ContainsKey("cut") ? Node.Cut()
            : node.TryGetValue("error", out var error) ? Node.Failed((string)error!)
            : node.TryGetValue("object", out var properties) ? Node.Object(ToProperties(properties))
            : node.TryGetValue("list", out var list) ? Node.List(((object?[])list!).Select(element => ToNode((Dictionary<string, object?>)element!)).ToList())
            : node.TryGetValue("value", out var value) ? Node.Value((string?)value)
            : throw new FormatException("A property in the earlier snapshot has no value.");
}
