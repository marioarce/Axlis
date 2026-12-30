using System.Globalization;

namespace Axlis.Migration.Catalog.Serialization;

/// <summary>
/// Reads the shared part of an item file. There are two formats: YAML, written by Unicorn, Sitecore CLI and
/// newer TDS projects, and the older <c>.item</c> format of TDS.
/// </summary>
internal static class SerializedItemReader
{
    private const string ItemMarker = "----item----";
    private const string FieldMarker = "----field----";
    private const string VersionMarker = "----version----";

    public static bool CanRead(string file)
        => file.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".item", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads an item that describes a template, a section or a field. Gives <c>null</c> for any other item, and
    /// for a YAML file that is not an item.
    /// </summary>
    public static async Task<SerializedItem?> ReadAsync(string file, CancellationToken cancellationToken)
    {
        var isYaml = file.EndsWith(".yml", StringComparison.OrdinalIgnoreCase);
        using var reader = new StreamReader(file);

        var firstLine = await ReadContentLineAsync(reader, cancellationToken).ConfigureAwait(false);
        if (!isYaml)
        {
            return firstLine.Text == ItemMarker
                ? await ReadTdsAsync(file, reader, firstLine.Number, cancellationToken).ConfigureAwait(false)
                : throw Error(file, firstLine.Number, $"the file does not start with '{ItemMarker}'.");
        }

        if (firstLine.Text != "---")
        {
            return null;
        }

        var secondLine = await ReadContentLineAsync(reader, cancellationToken).ConfigureAwait(false);
        return secondLine.Text?.StartsWith("ID:", StringComparison.Ordinal) == true
            ? await ReadYamlAsync(file, reader, firstLine.Number + secondLine.Number, secondLine.Text, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private static async Task<SerializedItem?> ReadYamlAsync(
        string file, StreamReader reader, int lineNumber, string idLine, CancellationToken cancellationToken)
    {
        // Only the lines before the languages. The template comes early, so large items such as media are left at once.
        var lines = new List<string> { idLine };
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line
            && !line.StartsWith("Languages:", StringComparison.Ordinal))
        {
            lines.Add(line);
            if (line.StartsWith("Template:", StringComparison.Ordinal)
                && !TemplateItemIds.IsPartOfTemplate(ParseId(file, lineNumber + lines.Count - 1, Unquote(line["Template:".Length..].Trim()))))
            {
                return null;
            }
        }

        var header = new Dictionary<string, string>(StringComparer.Ordinal);
        var fields = new Dictionary<Guid, string>();
        Guid? fieldId = null;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var content = line.TrimStart(' ');
            if (string.IsNullOrWhiteSpace(line) || content.StartsWith('#'))
            {
                continue;
            }

            var number = lineNumber + index;
            var startsField = content.StartsWith("- ", StringComparison.Ordinal);
            content = startsField ? content[2..] : content;
            var isHeader = !startsField && line[0] != ' ';
            var colon = content.IndexOf(':', StringComparison.Ordinal);
            if (colon < 1)
            {
                throw Error(file, number, $"expected 'name: value', but found '{content}'.");
            }

            var key = content[..colon];
            var text = content[(colon + 1)..];
            text = text.StartsWith(' ') ? text[1..] : text;
            var value = StartsBlock(text) ? ReadBlock(lines, ref index) : Unquote(text);

            if (isHeader)
            {
                header[key] = value;
            }
            else if (startsField)
            {
                fieldId = key == "ID" ? ParseId(file, number, value) : throw Error(file, number, $"expected the ID of a field, but found '{key}'.");
            }
            else if (key == "Value" && fieldId is { } id)
            {
                fields[id] = value;
            }
        }

        return Create(file, lineNumber, header, "ID", "Parent", "Template", "Path", fields);
    }

    /// <summary>Whether the text is '|', with or without an indent number and a sign for the last line breaks.</summary>
    private static bool StartsBlock(string text)
        => text.StartsWith('|') && text.AsSpan(1).TrimStart("123456789").TrimEnd("+-").IsEmpty;

    /// <summary>
    /// Reads the lines of a text block: all that are indented deeper than its key. The smallest indent is removed,
    /// because the indent differs between tools and the value itself can start with spaces.
    /// </summary>
    private static string ReadBlock(List<string> lines, ref int index)
    {
        static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

        var keyIndent = Indent(lines[index]);
        var block = new List<string>();
        while (index + 1 < lines.Count && (string.IsNullOrWhiteSpace(lines[index + 1]) || Indent(lines[index + 1]) > keyIndent))
        {
            index++;
            block.Add(string.IsNullOrWhiteSpace(lines[index]) ? string.Empty : lines[index]);
        }

        var indent = block.Where(line => line.Length > 0).Select(Indent).DefaultIfEmpty().Min();
        return string.Join('\n', block.Select(line => line.Length > 0 ? line[indent..] : line)).TrimEnd('\n');
    }

    private static string Unquote(string value)
        => value.Length >= 2 && value[0] == '"' && value[^1] == '"'
            ? value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal)
            : value;

    private static async Task<SerializedItem?> ReadTdsAsync(
        string file, StreamReader reader, int lineNumber, CancellationToken cancellationToken)
    {
        // Only the lines before the first version.
        var lines = new List<string>();
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line && line != VersionMarker)
        {
            lines.Add(line);
            if (line == FieldMarker && lines.Count(l => l == FieldMarker) == 1 && !DescribesTemplate(file, lineNumber, lines))
            {
                return null;
            }
        }

        var header = new Dictionary<string, string>(StringComparer.Ordinal);
        var fields = new Dictionary<Guid, string>();
        var firstField = lines.IndexOf(FieldMarker);
        ReadTdsProperties(file, lineNumber, lines, 0, firstField < 0 ? lines.Count : firstField, header);
        for (var start = firstField; start >= 0 && start < lines.Count;)
        {
            // The value has a length, but tools that change line endings make it wrong. The next marker is reliable.
            var next = lines.IndexOf(FieldMarker, start + 1);
            var end = next < 0 ? lines.Count : next;
            var properties = new Dictionary<string, string>(StringComparer.Ordinal);
            var valueStart = ReadTdsProperties(file, lineNumber, lines, start + 1, end, properties);
            var id = ParseId(file, lineNumber + start + 1, properties.GetValueOrDefault("field"));
            fields[id] = string.Join('\n', lines.Skip(valueStart).Take(end - valueStart)).TrimEnd('\n');
            start = next;
        }

        var item = Create(file, lineNumber, header, "id", "parent", "template", "path", fields);
        return TemplateItemIds.IsPartOfTemplate(item.TemplateId) ? item : null;
    }

    private static bool DescribesTemplate(string file, int lineNumber, List<string> lines)
    {
        var index = lines.FindIndex(line => line.StartsWith("template:", StringComparison.Ordinal));
        return index < 0
            || TemplateItemIds.IsPartOfTemplate(ParseId(file, lineNumber + index + 1, lines[index]["template:".Length..].Trim()));
    }

    /// <summary>Reads 'name: value' lines up to the empty line that ends them, and gives the index after it.</summary>
    private static int ReadTdsProperties(
        string file, int lineNumber, List<string> lines, int start, int end, Dictionary<string, string> properties)
    {
        for (var index = start; index < end; index++)
        {
            var line = lines[index];
            if (line.Length == 0)
            {
                return index + 1;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 1)
            {
                throw Error(file, lineNumber + index + 1, $"expected 'name: value', but found '{line}'.");
            }

            properties[line[..colon]] = line[(colon + 1)..].Trim();
        }

        return end;
    }

    private static SerializedItem Create(
        string file,
        int lineNumber,
        Dictionary<string, string> header,
        string id,
        string parent,
        string template,
        string path,
        Dictionary<Guid, string> fields)
    {
        string Require(string key) => header.TryGetValue(key, out var value) && value.Length > 0
            ? value
            : throw Error(file, lineNumber, $"the item has no '{key}'.");

        return new SerializedItem
        {
            File = file,
            Id = ParseId(file, lineNumber, Require(id)),
            ParentId = ParseId(file, lineNumber, Require(parent)),
            TemplateId = ParseId(file, lineNumber, Require(template)),
            Path = Require(path),
            SharedFields = fields,
        };
    }

    /// <summary>Reads the next line that is not empty, with the number of lines it took.</summary>
    private static async Task<(string? Text, int Number)> ReadContentLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var number = 0;
        string? line;
        do
        {
            line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            number++;
        }
        while (line is not null && string.IsNullOrWhiteSpace(line));

        return (line, number);
    }

    private static Guid ParseId(string file, int lineNumber, string? value)
        => Guid.TryParse(value, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw Error(file, lineNumber, $"'{value}' is not an ID.");

    private static CatalogFormatException Error(string file, int lineNumber, string message)
        => new($"{file}, line {lineNumber}: {message}");
}
