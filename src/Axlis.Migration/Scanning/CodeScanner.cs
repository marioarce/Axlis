using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>
/// Reads the C# code and the model types of the Razor views of a project, and reports its model classes and how
/// it uses the old library. It changes nothing, and needs neither a project file that builds nor the packages of
/// the project.
/// </summary>
public static class CodeScanner
{
    /// <summary>Scans all <c>.cs</c> and <c>.cshtml</c> files in a folder and its subfolders.</summary>
    /// <remarks>
    /// Folders named <c>bin</c>, <c>obj</c> and <c>node_modules</c>, folders with NuGet packages, links to other
    /// folders and folders that start with a dot are skipped.
    /// </remarks>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static ScanReport ScanFolder(string folder, CancellationToken cancellationToken = default)
        => ScanFolder(folder, [], cancellationToken);

    /// <summary>Scans a folder in which a person already named some models.</summary>
    /// <inheritdoc cref="ScanFolder(string, CancellationToken)"/>
    /// <param name="folder">The folder.</param>
    /// <param name="knownModels">
    /// Names of classes and interfaces, with their namespaces. They count as Glass Mapper models if the code does not
    /// show another library. Names that are not in the folder are ignored.
    /// </param>
    /// <param name="cancellationToken">Stops the scan.</param>
    public static ScanReport ScanFolder(string folder, IEnumerable<string> knownModels, CancellationToken cancellationToken = default)
    {
        return Read(folder, knownModels, cancellationToken).Report;
    }

    /// <summary>Scans a folder and keeps the code, for work that needs more than the report.</summary>
    /// <remarks><paramref name="planned"/> holds files that are not written yet, by their path.</remarks>
    internal static ScannedCode Read(
        string folder, IEnumerable<string> knownModels, CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? planned = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The folder '{folder}' does not exist.");
        }

        var trees = SourceFolder.Parse(folder, cancellationToken);
        if (planned != null)
        {
            trees.AddRange(planned.Select(file => CSharpSyntaxTree.ParseText(
                file.Value, new CSharpParseOptions(LanguageVersion.Latest), file.Key, System.Text.Encoding.UTF8, cancellationToken)));
        }

        var views = RazorViews.Parse(folder, cancellationToken);
        var compilation = CSharpCompilation.Create(
            "Scan",
            trees.Concat(views),
            [.. PlatformReferences.All, KnownLibraries.Compilation.ToMetadataReference()],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var unclear = new UnclearList();
        var usage = new LibraryUsage(unclear);
        foreach (var tree in trees)
        {
            if (tree.GetDiagnostics(cancellationToken).FirstOrDefault(found => found.Severity == DiagnosticSeverity.Error) is { } error)
            {
                unclear.Add(error.Location, "The file has a syntax error, so parts of it may be missing from the counts.");
            }

            usage.Read(tree.GetCompilationUnitRoot(cancellationToken), compilation.GetSemanticModel(tree), cancellationToken);
        }

        foreach (var view in views)
        {
            usage.ReadView(view.GetCompilationUnitRoot(cancellationToken), compilation.GetSemanticModel(view));
        }

        var finder = new ModelFinder(usage, unclear);
        var models = finder.Find(knownModels.ToHashSet(StringComparer.Ordinal));
        var values = new ValueReader(compilation);
        var attributes = new AttributeReader(values);
        var maps = new GlassMapReader(usage.DeclaredTypes, values);
        var reader = new ModelReader(attributes, maps);
        var report = new ScanReport
        {
            Files = trees.Count,
            Views = views.Count,
            Models = models
                .Select(model => reader.Describe(model.Key, models, finder.AskedFor.Contains(model.Key), finder))
                .OrderBy(model => model.Name, StringComparer.Ordinal)
                .ToList(),
            PropertyTypes = ModelReader.CountPropertyTypes(models),
            LibraryCalls = usage.Calls
                .GroupBy(call => call)
                .Select(calls => new LibraryCallCount(calls.Key.Library, calls.Key.Method, calls.Count()))
                .OrderBy(call => call.Library)
                .ThenByDescending(call => call.Count)
                .ThenBy(call => call.Method, StringComparer.Ordinal)
                .ToList(),
            BridgeReads = usage.BridgeReads,
            Unclear = unclear.ToList(),
            DeclaredTypes = usage.DeclaredTypes.Select(type => type.ToDisplayString()).ToHashSet(StringComparer.Ordinal),
        };
        return new ScannedCode(compilation, trees, models, usage, reader, maps, attributes, report, finder.ClassOf, finder.SeveralClasses);
    }

    /// <summary>Gets the place of a syntax node.</summary>
    internal static CodeLocation ToCodeLocation(Location location)
        => new(location.SourceTree!.FilePath, location.GetLineSpan().StartLinePosition.Line + 1);
}

/// <summary>The code of a folder, with the meaning of its names.</summary>
internal sealed record ScannedCode(
    CSharpCompilation Compilation,
    IReadOnlyList<SyntaxTree> Trees,
    IReadOnlyDictionary<INamedTypeSymbol, ModelLibrary> Models,
    LibraryUsage Usage,
    ModelReader Reader,
    GlassMapReader Maps,
    AttributeReader Attributes,
    ScanReport Report,
    IReadOnlyDictionary<INamedTypeSymbol, INamedTypeSymbol> ClassOf,
    IReadOnlyDictionary<INamedTypeSymbol, List<INamedTypeSymbol>> SeveralClasses);
