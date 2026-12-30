using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>
/// The names of the libraries that the scan recognizes. They are compiled from <c>KnownLibraries.txt</c>, so the
/// scan needs neither the libraries nor Sitecore.
/// </summary>
internal static class KnownLibraries
{
    /// <summary>The attribute with the template ID that Synthesis writes on a generated interface.</summary>
    public const string SynthesisTemplate = "Synthesis.Synchronization.RepresentsSitecoreTemplateAttribute";

    private const string AssemblyName = "Axlis.Migration.KnownLibraries";

    // Short names that other libraries and projects also use. Alone they say nothing about the library.
    private static readonly HashSet<string> CommonNames =
    [
        "As", "Cast", "CreateItem", "CreateType", "Delete", "DeleteItem", "Editable", "ExtensionMethods",
        "FieldExtensions", "FieldType", "File", "GetContext", "GetDataSource", "GetItem", "GetItems", "GetLayout",
        "HasValue", "IFieldType", "Image", "ItemExtensions", "Link", "Map", "MoveItem", "Populate", "Query",
        "QueryRelative", "QuerySingle", "RenderImage", "RenderLink", "RequestContext", "Save", "SaveItem",
        "ApplyStandardFilters", "BaseItem", "IBaseItem", "AddVersion", "BeginRenderLink", "EditFrame",
    ];

    /// <summary>The compiled names.</summary>
    public static CSharpCompilation Compilation { get; } = Compile();

    // The field classes are left out: Sitecore has classes with the same names.
    private static readonly ILookup<string, ModelLibrary> TypeNames = GetTypes(Compilation.Assembly.GlobalNamespace)
        .Where(type => LibraryOf(type) != null && type.ContainingNamespace.Name != "FieldTypes")
        .Select(type => (Name: WithoutAttributeSuffix(type.Name), Library: LibraryOf(type)!.Value))
        .Distinct()
        .ToLookup(entry => entry.Name, entry => entry.Library);

    private static readonly ILookup<string, ModelLibrary> MethodNames = GetTypes(Compilation.Assembly.GlobalNamespace)
        .Where(type => LibraryOf(type) is ModelLibrary.Glass or ModelLibrary.Synthesis)
        .SelectMany(type => type.GetMembers().OfType<IMethodSymbol>())
        .Where(method => method.MethodKind == MethodKind.Ordinary)
        .Select(method => (method.Name, Library: LibraryOf(method)!.Value))
        .Distinct()
        .ToLookup(entry => entry.Name, entry => entry.Library);

    /// <summary>Gets the library that defines a symbol, or <c>null</c> for anything else, Sitecore included.</summary>
    public static ModelLibrary? LibraryOf(ISymbol? symbol)
    {
        if (symbol?.ContainingAssembly?.Name != AssemblyName)
        {
            return null;
        }

        return symbol.ContainingNamespace.ToDisplayString().Split('.')[0] switch
        {
            "Glass" => ModelLibrary.Glass,
            "Synthesis" => ModelLibrary.Synthesis,
            "Axlis" => ModelLibrary.Axlis,
            _ => null,
        };
    }

    /// <summary>Whether a symbol is the library type with this full name.</summary>
    public static bool Is(ISymbol? symbol, string fullName)
        => LibraryOf(symbol) != null && symbol!.OriginalDefinition.ToDisplayString(NameFormat) == fullName;

    /// <summary>The libraries that have a type with this name. Names that are common elsewhere give nothing.</summary>
    public static IEnumerable<ModelLibrary> FindByTypeName(string name)
        => CommonNames.Contains(name) ? [] : TypeNames[WithoutAttributeSuffix(name)];

    /// <summary>
    /// The old libraries that have a method with this name. For a name that is common elsewhere, only libraries
    /// that the file imports.
    /// </summary>
    public static IEnumerable<ModelLibrary> FindByMethodName(string name, CompilationUnitSyntax file)
        => MethodNames[name].Where(library => !CommonNames.Contains(name) || Imports(file, library));

    /// <summary>The name of a library for people.</summary>
    public static string DisplayName(ModelLibrary library) => library switch
    {
        ModelLibrary.Glass => "Glass Mapper",
        ModelLibrary.Axlis => "Axlis.ORM",
        _ => library.ToString(),
    };

    private static SymbolDisplayFormat NameFormat { get; } = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private static bool Imports(CompilationUnitSyntax file, ModelLibrary library)
        => file.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Any(directive => directive.Name?.ToString().Split('.')[0] == library.ToString());

    private static string WithoutAttributeSuffix(string name)
        => name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;

    private static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceSymbol @namespace)
        => @namespace.GetTypeMembers().Concat(@namespace.GetNamespaceMembers().SelectMany(GetTypes));

    private static CSharpCompilation Compile()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("KnownLibraries.txt")!;
        using var reader = new StreamReader(stream);
        return CSharpCompilation.Create(
            AssemblyName,
            [CSharpSyntaxTree.ParseText(reader.ReadToEnd())],
            PlatformReferences.All,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }
}
