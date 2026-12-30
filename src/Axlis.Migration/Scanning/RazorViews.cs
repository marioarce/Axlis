using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axlis.Migration.Scanning;

/// <summary>
/// Turns the <c>@model</c> or <c>@inherits</c> line of each Razor view into a small class, so that the compiler
/// resolves its names like those of the project. Nothing else of a view is read.
/// </summary>
internal static partial class RazorViews
{
    // Razor imports these for every view.
    private static readonly string[] DefaultNamespaces = ["System", "System.Collections.Generic", "System.IO", "System.Linq"];

    /// <summary>Reads all views. A line in a tree has the same number as in the view.</summary>
    public static List<SyntaxTree> Parse(string folder, CancellationToken cancellationToken)
    {
        var settings = ReadSettings(folder);
        var trees = new List<SyntaxTree>();
        foreach (var file in SourceFolder.FindFiles(folder, ".cshtml"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ToCode(ReadLines(Path.Combine(folder, file)), GetSettings(settings, file), trees.Count) is { } code)
            {
                trees.Add(CSharpSyntaxTree.ParseText(code, path: file, cancellationToken: cancellationToken));
            }
        }

        return trees;
    }

    // A comment becomes empty, but keeps its line breaks.
    private static string[] ReadLines(string file)
        => Comment().Replace(File.ReadAllText(file), comment => new string('\n', comment.Value.Count(letter => letter == '\n'))).Split('\n');

    private static string? ToCode(string[] lines, ViewSettings settings, int number)
    {
        var directive = lines
            .Select((line, index) => (Match: ModelDirective().Match(line), Index: index))
            .FirstOrDefault(line => line.Match.Success);
        if (directive.Match is not { Success: true } match)
        {
            return null;
        }

        var type = match.Groups["type"].Value;
        var usings = lines.Select(line => UsingDirective().Match(line))
            .Where(line => line.Success)
            .Select(line => line.Groups["name"].Value)
            .Concat(settings.Namespaces)
            .Concat(DefaultNamespaces)
            .Distinct();

        var code = new StringBuilder();
        foreach (var name in usings)
        {
            code.Append("using ").Append(name).Append("; ");
        }

        // The type stays on its line, so that a report shows the right place.
        code.Append("class View_").Append(number).Append('\n', directive.Index);
        return (match.Groups["kind"].Value == "inherits" ? code.Append($" : {type} {{ }}")
            : settings.BaseType != null ? code.Append($" : global::{settings.BaseType}<{type}> {{ }}")
            : code.Append($" {{ {type} Model; }}")).ToString();
    }

    // A web.config applies to its folder and all folders below it.
    private static ViewSettings GetSettings(Dictionary<string, ViewSettings> settings, string file)
    {
        var namespaces = new List<string>();
        string? baseType = null;
        for (var folder = file; folder.Length > 0;)
        {
            folder = folder.Contains('/') ? folder[..folder.LastIndexOf('/')] : string.Empty;
            if (settings.TryGetValue(folder, out var found))
            {
                namespaces.AddRange(found.Namespaces);
                baseType ??= found.BaseType;
            }
        }

        return new ViewSettings(namespaces, baseType);
    }

    private static Dictionary<string, ViewSettings> ReadSettings(string folder)
    {
        var settings = new Dictionary<string, ViewSettings>(StringComparer.Ordinal);
        foreach (var file in SourceFolder.FindFiles(folder, ".config"))
        {
            if (Path.GetFileName(file).Equals("web.config", StringComparison.OrdinalIgnoreCase)
                && ReadPages(Path.Combine(folder, file)) is { } pages)
            {
                settings[file.Contains('/') ? file[..file.LastIndexOf('/')] : string.Empty] = new ViewSettings(
                    pages.Descendants("namespaces").Elements("add")
                        .Select(add => (string?)add.Attribute("namespace"))
                        .OfType<string>()
                        .Where(name => Name().IsMatch(name))
                        .ToList(),
                    ReadBaseType((string?)pages.Attribute("pageBaseType")));
            }
        }

        return settings;
    }

    // The value is a class, with or without its assembly.
    private static string? ReadBaseType(string? value)
        => value?.Split(',')[0].Trim() is { } name && Name().IsMatch(name) ? name : null;

    private static XElement? ReadPages(string file)
    {
        try
        {
            return XDocument.Load(file).Root?.Element("system.web.webPages.razor")?.Element("pages");
        }
        catch (XmlException)
        {
            // Only the names from this file are missing. The views that need them are listed as unclear.
            return null;
        }
    }

    [GeneratedRegex(@"^\s*@(?<kind>model|inherits)\s+(?<type>[^\s;{}/][^;{}/]*?)\s*;?\s*$")]
    private static partial Regex ModelDirective();

    [GeneratedRegex(@"^\s*@using\s+(?<name>[\w.]+|\w+\s*=\s*[\w.<>, ]+)\s*;?\s*$")]
    private static partial Regex UsingDirective();

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"^\w+(\.\w+)*$")]
    private static partial Regex Name();

    private sealed record ViewSettings(IReadOnlyList<string> Namespaces, string? BaseType);
}
