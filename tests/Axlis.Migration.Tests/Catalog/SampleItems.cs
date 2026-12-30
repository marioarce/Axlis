using System.Text;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>An item of a made-up site, with what each serialization format needs.</summary>
internal sealed record SampleItem(Guid Id, Guid ParentId, Guid TemplateId, string Path, params (Guid Id, string Name, string Value)[] SharedFields)
{
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>
/// Made-up templates as serialized items, and writers for the formats of the tools. The writers follow the
/// layout of files that the tools wrote for public projects.
/// </summary>
internal static class SampleItems
{
    private static readonly Guid Folder = new("0437fee2-44c9-46a6-abe9-28858d9fee8c");
    private static readonly Guid Template = new("ab86861a-6030-46c5-b394-e8f99e8b87db");
    private static readonly Guid Section = new("e269fbb5-3750-427a-9149-7aa950b49301");
    private static readonly Guid Field = new("455a3e98-a627-4b40-8035-e683a0331ac7");
    private const string Root = "/sitecore/templates/Project/Sample";

    /// <summary>Two templates with all kinds of fields, and items that must stay out of the catalog.</summary>
    public static IReadOnlyList<SampleItem> All { get; } =
    [
        new(Id(1), Id(100), Folder, Root),

        new(Id(10), Id(1), Template, $"{Root}/Page-Base", Icon("Office/32x32/page.png")),
        new(Id(11), Id(10), Section, $"{Root}/Page-Base/Meta: data"),
        new(Id(12), Id(11), Field, $"{Root}/Page-Base/Meta: data/Título", Type("Single-Line Text")),
        // A field that stores no type.
        new(Id(13), Id(11), Field, $"{Root}/Page-Base/Meta: data/Old", Shared("1"), Unversioned("1")),

        // The IDs of the base templates are not in alphabetical order.
        new(Id(20), Id(1), Template, $"{Root}/Banner", BaseTemplates(Id(10), Id(9)), StandardValues(Id(29))),
        new(Id(21), Id(20), Section, $"{Root}/Banner/Content"),
        new(Id(22), Id(21), Field, $"{Root}/Banner/Content/Target", Source("a=\"b\"\nc: d"), Type("General Link with Search"), Shared("1")),
        new(Id(23), Id(21), Field, $"{Root}/Banner/Content/Alt", Type("Single-Line Text"), Shared(""), Unversioned("1")),
        new(Id(24), Id(20), Section, $"{Root}/Banner/Extra"),
        new(Id(25), Id(24), Field, $"{Root}/Banner/Extra/Count", Type("Integer"), Unversioned("0")),
        new(Id(29), Id(20), Id(20), $"{Root}/Banner/__Standard Values"),

        // Default values that have the template of a field, as in Sitecore's own templates.
        new(Id(30), Id(20), Field, $"{Root}/Banner/__Standard Values", Shared("1")),
        new(Id(40), Id(100), Id(20), "/sitecore/content/Sample/Home banner", (Id(22), "Target", "x")),
    ];

    public static (Guid Id, string Name, string Value) Type(string value) => (new("ab162cc0-dc80-4abf-8871-998ee5d7ba32"), "Type", value);

    public static (Guid Id, string Name, string Value) BaseTemplates(params Guid[] ids)
        => (new("12c33f3f-86c5-43a5-aeb4-5598cec45116"), "__Base template", string.Join('|', ids.Select(Braces)));

    /// <summary>Writes one file for each item, in folders that follow the item path.</summary>
    public static void Write(string folder, string extension, Func<SampleItem, string> format, IEnumerable<SampleItem>? items = null)
    {
        foreach (var item in items ?? All)
        {
            var file = Path.Combine(folder, item.Path[1..].Replace(':', '_') + extension);
            file = File.Exists(file) ? Path.ChangeExtension(file, $"_{item.Id:N}{extension}") : file;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, format(item), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
    }

    /// <summary>The YAML of Unicorn, which names the database and indents text blocks by four spaces.</summary>
    public static string Unicorn(SampleItem item) => Yaml(item, "DB: master\n", blockIndent: 4);

    /// <summary>The YAML of Sitecore CLI, without the database, and with text blocks indented by two spaces.</summary>
    public static string SitecoreCli(SampleItem item) => Yaml(item, string.Empty, blockIndent: 2);

    /// <summary>The older <c>.item</c> format of TDS.</summary>
    public static string Tds(SampleItem item)
    {
        var text = new StringBuilder($"""
            ----item----
            version: 1
            id: {Braces(item.Id)}
            database: master
            path: {item.Path}
            parent: {Braces(item.ParentId)}
            name: {item.Name}
            master: {Braces(Guid.Empty)}
            template: {Braces(item.TemplateId)}
            templatekey: Sample


            """.ReplaceLineEndings("\n"));
        foreach (var field in item.SharedFields)
        {
            AppendTdsField(text, field.Id, field.Name, field.Value);
        }

        // A field with the ID of the type, to prove that values of a version are not read.
        text.Append("----version----\nlanguage: en\nversion: 1\nrevision: \n\n");
        AppendTdsField(text, Type("").Id, "Type", "from a version");
        return text.ToString();
    }

    private static string Yaml(SampleItem item, string database, int blockIndent)
    {
        var text = new StringBuilder("---\n")
            .Append($"ID: \"{item.Id}\"\nParent: \"{item.ParentId}\"\nTemplate: \"{item.TemplateId}\"\n")
            .Append($"Path: {Scalar(item.Path, 0, blockIndent)}\n{database}");
        if (item.SharedFields.Length > 0)
        {
            text.Append("SharedFields:\n");
            foreach (var field in item.SharedFields.OrderBy(field => field.Id))
            {
                // Both tools put each ID of a list on its own line.
                var value = field.Name == "__Base template" ? field.Value.Replace('|', '\n') : field.Value;
                text.Append($"- ID: \"{field.Id}\"\n  Hint: {field.Name}\n  Value: {Scalar(value, 2, blockIndent)}\n");
            }
        }

        // A field with the ID of the type, to prove that values of a version are not read.
        return text.Append("Languages:\n- Language: en\n  Versions:\n  - Version: 1\n    Fields:\n")
            .Append($"    - ID: \"{Type("").Id}\"\n      Hint: Type\n      Value: from a version\n")
            .ToString();
    }

    private static string Scalar(string value, int indent, int blockIndent)
    {
        if (value.IndexOfAny(['\n', '"', '\\']) >= 0)
        {
            var spaces = new string(' ', indent + blockIndent);
            return "|\n" + spaces + value.Replace("\n", "\n" + spaces, StringComparison.Ordinal);
        }

        return value.IndexOfAny([':', '[', ']', '{', '}', '!', '?', '-']) >= 0 ? $"\"{value}\"" : value;
    }

    private static void AppendTdsField(StringBuilder text, Guid id, string name, string value)
        => text.Append($"----field----\nfield: {Braces(id)}\nname: {name}\nkey: {name.ToLowerInvariant()}\n")
            .Append($"content-length: {value.Length}\n\n{value}\n");

    private static (Guid Id, string Name, string Value) Icon(string value) => (new("06d5295c-ed2f-4a54-9bf2-26228d113318"), "__Icon", value);

    public static (Guid Id, string Name, string Value) Source(string value) => (new("1eb8ae32-e190-44a6-968d-ed904c794ebf"), "Source", value);

    private static (Guid Id, string Name, string Value) StandardValues(Guid id) => (new("f7d48a55-2158-4f02-9356-756654404f73"), "__Standard values", Braces(id));

    private static (Guid Id, string Name, string Value) Shared(string value) => (new("be351a73-fcb0-4213-93fa-c302d8ab4f51"), "Shared", value);

    private static (Guid Id, string Name, string Value) Unversioned(string value) => (new("39847666-389d-409b-95bd-f2016f11eed5"), "Unversioned", value);

    private static string Braces(Guid id) => id.ToString("B").ToUpperInvariant();

    private static Guid Id(int number) => Samples.Id(number);
}
