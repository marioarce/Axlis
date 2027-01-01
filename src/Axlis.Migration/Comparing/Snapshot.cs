using System.Text.Json;

namespace Axlis.Migration.Comparing;

/// <summary>What Glass Mapper returned for one property, or for one element of a list.</summary>
internal abstract record SnapshotNode;

internal sealed record ValueNode(string? Value) : SnapshotNode;

internal sealed record ObjectNode(IReadOnlyList<KeyValuePair<string, SnapshotNode>> Properties) : SnapshotNode;

internal sealed record ListNode(IReadOnlyList<SnapshotNode> Elements) : SnapshotNode;

internal sealed record ErrorNode(string Message) : SnapshotNode;

internal sealed record CutNode : SnapshotNode;

/// <summary>One item. <see cref="Properties"/> is <c>null</c> when Glass Mapper did not return the item.</summary>
internal sealed record SnapshotItem(string Id, string Path, ObjectNode? Properties);

internal sealed record SnapshotModel(string Name, IReadOnlyList<SnapshotItem> Items);

/// <summary>The file that the snapshot page writes.</summary>
internal sealed record Snapshot(
    string? Sitecore, string? GlassMapper, string Database, string Language, string Site, IReadOnlyList<SnapshotModel> Models)
{
    private const int SchemaVersion = 1;

    public static Snapshot Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 256 });
            return Read(document.RootElement);
        }
        catch (JsonException exception)
        {
            throw new SnapshotFormatException($"{path}: The file is not valid JSON. {exception.Message}", exception);
        }
        catch (SnapshotFormatException exception)
        {
            throw new SnapshotFormatException($"{path}: {exception.Message}", exception);
        }
    }

    private static Snapshot Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number)
        {
            throw new SnapshotFormatException("This is no snapshot: it has no 'schemaVersion'.");
        }

        if (!version.TryGetInt32(out var number) || number != SchemaVersion)
        {
            throw new SnapshotFormatException($"The snapshot has the version {version.GetRawText()}, and this tool reads version {SchemaVersion}.");
        }

        var models = GetArray(root, "models", string.Empty)
            .Select((model, index) => ReadModel(model, $"models[{index}]"))
            .ToList();
        RequireUnique(models.Select(model => model.Name), StringComparer.Ordinal, "model", "models");
        return new Snapshot(
            GetOptionalText(root, "sitecore"),
            GetOptionalText(root, "glassMapper"),
            GetText(root, "database", string.Empty),
            GetText(root, "language", string.Empty),
            GetText(root, "site", string.Empty),
            models);
    }

    private static SnapshotModel ReadModel(JsonElement model, string at)
    {
        var name = GetText(model, "model", at);
        var items = GetArray(model, "items", at)
            .Select((item, index) => ReadItem(item, $"{at}.items[{index}]"))
            .ToList();
        RequireUnique(items.Select(item => item.Id), StringComparer.OrdinalIgnoreCase, "item", at);
        return new SnapshotModel(name, items);
    }

    private static SnapshotItem ReadItem(JsonElement item, string at)
    {
        var id = GetText(item, "id", at);
        var path = GetText(item, "path", at);
        if (item.TryGetProperty("missing", out var missing) && missing.ValueKind == JsonValueKind.True)
        {
            return new SnapshotItem(id, path, null);
        }

        return item.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
            ? new SnapshotItem(id, path, ReadObject(properties, $"{at}.properties"))
            : throw new SnapshotFormatException($"'{at}' needs 'properties', or 'missing' with true.");
    }

    private static ObjectNode ReadObject(JsonElement element, string at)
    {
        var properties = element.EnumerateObject()
            .Select(property => KeyValuePair.Create(property.Name, ReadNode(property.Value, $"{at}.{property.Name}")))
            .ToList();
        RequireUnique(properties.Select(property => property.Key), StringComparer.Ordinal, "property", at);
        return new ObjectNode(properties);
    }

    private static SnapshotNode ReadNode(JsonElement element, string at)
    {
        var parts = element.ValueKind == JsonValueKind.Object ? element.EnumerateObject().ToList() : [];
        var node = parts.Count != 1 ? null : (parts[0].Name, parts[0].Value.ValueKind) switch
        {
            ("value", JsonValueKind.String or JsonValueKind.Null) => new ValueNode(parts[0].Value.GetString()),
            ("object", JsonValueKind.Object) => ReadObject(parts[0].Value, at),
            ("list", JsonValueKind.Array) => new ListNode(
                parts[0].Value.EnumerateArray().Select((child, index) => ReadNode(child, $"{at}[{index}]")).ToList()),
            ("error", JsonValueKind.String) => new ErrorNode(parts[0].Value.GetString()!),
            ("cut", JsonValueKind.True) => (SnapshotNode)new CutNode(),
            _ => null,
        };
        return node ?? throw new SnapshotFormatException(
            $"'{at}' needs exactly one of 'value' (text or null), 'object', 'list', 'error' (text) or 'cut' (true).");
    }

    private static IEnumerable<JsonElement> GetArray(JsonElement element, string name, string at)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.Array
            ? found.EnumerateArray()
            : throw new SnapshotFormatException($"{Where(at)} needs the list '{name}'.");

    private static string GetText(JsonElement element, string name, string at)
        => element.ValueKind == JsonValueKind.Object && GetOptionalText(element, name) is { } text
            ? text
            : throw new SnapshotFormatException($"{Where(at)} needs the text '{name}'.");

    private static string? GetOptionalText(JsonElement element, string name)
        => element.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;

    private static string Where(string at) => at.Length == 0 ? "The snapshot" : $"'{at}'";

    // Names of classes and properties are case-sensitive in C#, and item IDs are not.
    private static void RequireUnique(IEnumerable<string> names, StringComparer comparer, string what, string at)
    {
        var seen = new HashSet<string>(comparer);
        foreach (var name in names)
        {
            if (!seen.Add(name))
            {
                throw new SnapshotFormatException($"{Where(at)} has the {what} '{name}' twice.");
            }
        }
    }
}
