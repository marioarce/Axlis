using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axlis.Migration.Catalog;

/// <summary>Reads and writes the JSON of a template catalog.</summary>
internal static class CatalogJson
{
    private const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,

        // Keeps letters such as "é" and "&" readable. The file is never placed inside HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(IReadOnlyList<CatalogTemplate> templates)
    {
        var json = JsonSerializer.Serialize(new CatalogFile { SchemaVersion = SchemaVersion, Templates = templates }, Options);

        // The serializer uses the line ending of the operating system. Line breaks inside values are escaped,
        // so only the layout changes here.
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    public static IReadOnlyList<CatalogTemplate> Read(string json)
    {
        try
        {
            // The version comes first: a newer file can have properties that this version does not know.
            RequireKnownVersion(json);
            var file = JsonSerializer.Deserialize<CatalogFile>(json, Options)!;
            return file.Templates ?? throw new CatalogFormatException("The catalog has no list of templates.");
        }
        catch (JsonException exception)
        {
            throw new CatalogFormatException($"The catalog is not valid. {exception.Message}", exception);
        }
    }

    private static void RequireKnownVersion(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("schemaVersion", out var version))
        {
            throw new CatalogFormatException("The catalog has no schemaVersion.");
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != SchemaVersion)
        {
            throw new CatalogFormatException(
                $"The catalog has schemaVersion {version.GetRawText()}. This version of Axlis.Migration reads schemaVersion {SchemaVersion}.");
        }
    }

    private sealed class CatalogFile
    {
        [JsonPropertyOrder(0)]
        public required int SchemaVersion { get; init; }

        [JsonPropertyOrder(1)]
        public required IReadOnlyList<CatalogTemplate> Templates { get; init; }
    }
}
