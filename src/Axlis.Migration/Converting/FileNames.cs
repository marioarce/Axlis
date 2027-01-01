using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>
/// Writes the names of Axlis.ORM in one file, and remembers which namespaces the file has to import for them. If an
/// import would change the meaning of a name in the file, the names are written in full instead.
/// </summary>
internal sealed class FileNames
{
    /// <summary>The namespace of <c>ExtendedItem</c>.</summary>
    public const string Core = "Axlis.ORM.Core";

    /// <summary>The namespace of the field classes.</summary>
    public const string Fields = "Axlis.ORM.Core.FieldTypes";

    /// <summary>The namespace of the attributes.</summary>
    public const string Attributes = "Axlis.ORM.Attributes";

    /// <summary>The namespace of the bridge to Glass Mapper.</summary>
    public const string Bridge = "Axlis.ORM.Bridge.GlassMapper";

    private const string GlassPrefix = "Glass.Mapper";

    /// <summary>The public types of the namespaces that a converted file imports.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Types = new Dictionary<string, string[]>
    {
        [Core] =
        [
            "AxesAdapter", "BaseItem", "ExtendedItem", "ExtendedItemExtensions", "ExtendedItemIdComparer", "IBaseTemplateLoader",
            "IItemChildrenLoader", "IItemLazyLoader", "IItemReader", "Item", "ItemChildrenData", "ItemConverter", "ItemFieldValues",
            "ItemTemplate", "ItemTemplateField",
        ],
        [Fields] =
        [
            "BaseField", "BooleanField", "DateField", "FileField", "HyperlinkField", "ImageField", "IntegerField",
            "ItemReferenceField", "MultilistField", "NameValueListField", "NumberField", "TextField",
        ],
        [Attributes] = ["SitecoreFieldAttribute", "SitecoreTemplateAttribute"],
        [Bridge] = ["AddBridgeSteps", "AddConvertedClasses", "BridgeConfigurator", "GlassBridge"],
    };

    // Types of these namespaces have the names of field classes. The scan does not know the whole of Sitecore.
    private static readonly string[] SameFieldNames = ["Sitecore.Data.Fields", "Glass.Mapper.Sc.Fields"];

    private readonly SemanticModel _model;
    private readonly int _position;
    private readonly HashSet<string> _usedNames;
    private readonly HashSet<string> _imports;
    private readonly SortedSet<string> _needed = new(StringComparer.Ordinal);
    private readonly List<UsingDirectiveSyntax> _oldGlass;
    private readonly List<UsingDirectiveSyntax> _oldBridge;

    /// <summary>Reads the names of a file.</summary>
    /// <param name="root">The file.</param>
    /// <param name="model">The meaning of its names.</param>
    /// <param name="removed">The attributes that the conversion removes.</param>
    /// <param name="replaced">Code that the conversion writes again, so its names may go.</param>
    public FileNames(
        CompilationUnitSyntax root, SemanticModel model, IReadOnlySet<AttributeSyntax> removed, IReadOnlySet<SyntaxNode>? replaced = null)
    {
        var usings = root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Where(IsPlain)
            .ToList();
        var names = root.DescendantNodes(node => node is not UsingDirectiveSyntax && !(node is AttributeSyntax attribute && removed.Contains(attribute))
                && replaced?.Contains(node) != true)
            .OfType<SimpleNameSyntax>()
            .ToList();

        _model = model;
        _position = root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault()?.OpenBraceToken.SpanStart ?? 0;
        _usedNames = names.Select(name => name.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        _imports = usings.Select(GetNamespace).ToHashSet(StringComparer.Ordinal);

        // A name that nothing in the folder declares can come from Glass Mapper, so the import stays.
        NeedsGlass = names.Any(name => name.Parent is not NameColonSyntax and not NameEqualsSyntax && MayBeGlass(name, model));
        _oldGlass = NeedsGlass ? [] : usings.Where(IsGlass).ToList();
        // The import of the bridge goes with the last call.
        _oldBridge = replaced is { Count: > 0 } && !_usedNames.Contains("GlassBridge")
            ? usings.Where(directive => GetNamespace(directive) == Bridge).ToList()
            : [];
    }

    /// <summary>Whether the file still needs its imports of Glass Mapper.</summary>
    public bool NeedsGlass { get; }

    /// <summary>The imports that the converted file does not need any more.</summary>
    public IReadOnlyList<UsingDirectiveSyntax> OldUsings => _needed.Contains(Bridge) ? _oldGlass : [.. _oldGlass, .. _oldBridge];

    /// <summary>The namespaces that the file has to import and does not import yet.</summary>
    public IEnumerable<string> NewUsings => _needed.Where(name => !_imports.Contains(name));

    /// <summary>Writes the name of a field class.</summary>
    public string WriteFieldClass(string name) => Write(Fields, name, SameFieldNames.Any(Keeps));

    /// <summary>Writes the name of an attribute, without its ending.</summary>
    public string WriteAttribute(string name) => Write(Attributes, name, NeedsGlass && _imports.Any(import => import.StartsWith(GlassPrefix, StringComparison.Ordinal)));

    /// <summary>Writes the name of the class of the bridge.</summary>
    public string WriteBridge() => Write(Bridge, "GlassBridge", false);

    /// <summary>Writes the name of the base class of converted models.</summary>
    public string WriteExtendedItem() => Write(Core, "ExtendedItem", false);

    /// <summary>Makes sure that the file imports a namespace.</summary>
    public void Need(string @namespace) => _needed.Add(@namespace);

    /// <summary>Whether a directive imports a namespace, and is no alias and not static.</summary>
    public static bool IsPlain(UsingDirectiveSyntax directive)
        => directive is { Alias: null, Name: not null } && directive.StaticKeyword.IsKind(SyntaxKind.None);

    /// <summary>The namespace that a directive imports.</summary>
    public static string GetNamespace(UsingDirectiveSyntax directive) => directive.Name!.ToString().Replace("global::", string.Empty, StringComparison.Ordinal);

    private string Write(string @namespace, string name, bool isAmbiguous)
    {
        var changesMeaning = !_imports.Contains(@namespace)
            && Types[@namespace].Any(type => _usedNames.Contains(type) || _usedNames.Contains(WithoutSuffix(type)));
        if (isAmbiguous || changesMeaning || HasOtherMeaning(@namespace, name))
        {
            return $"{@namespace}.{name}";
        }

        _needed.Add(@namespace);
        return name;
    }

    // The project can have a class of its own with this name.
    private bool HasOtherMeaning(string @namespace, string name)
        => _model.LookupNamespacesAndTypes(_position, name: name)
            .Concat(@namespace == Attributes ? _model.LookupNamespacesAndTypes(_position, name: name + "Attribute") : [])
            .Any(symbol => symbol.ContainingNamespace?.ToDisplayString() != @namespace
                && (NeedsGlass || KnownLibraries.LibraryOf(symbol) != ModelLibrary.Glass));

    private bool Keeps(string @namespace) => _imports.Contains(@namespace) && !OldUsings.Any(old => GetNamespace(old) == @namespace);

    private static bool IsGlass(UsingDirectiveSyntax directive) => GetNamespace(directive).StartsWith(GlassPrefix, StringComparison.Ordinal);

    private static bool MayBeGlass(SimpleNameSyntax name, SemanticModel model)
    {
        var info = model.GetSymbolInfo(name);
        var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        return symbol switch
        {
            null => !name.IsVar && !IsMember(name),
            INamespaceSymbol => false,
            _ => KnownLibraries.LibraryOf(symbol) == ModelLibrary.Glass || symbol.Kind == SymbolKind.ErrorType,
        };
    }

    // The part after a dot is found through what is in front of it, not through an import.
    private static bool IsMember(SimpleNameSyntax name)
        => (name.Parent is MemberAccessExpressionSyntax member && member.Name == name)
            || (name.Parent is QualifiedNameSyntax qualified && qualified.Right == name);

    private static string WithoutSuffix(string type)
        => type.EndsWith("Attribute", StringComparison.Ordinal) ? type[..^"Attribute".Length] : type;
}
