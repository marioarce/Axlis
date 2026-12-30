using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the properties and the own code of a model.</summary>
internal static class ModelReader
{
    private static readonly SymbolDisplayFormat TypeFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    /// <summary>Makes the report entry of a model.</summary>
    public static ScannedModel Describe(INamedTypeSymbol type, ModelLibrary library)
    {
        var declarations = GetDeclarations(type).ToList();

        // The part that someone wrote is more useful than the generated one.
        var main = declarations.FirstOrDefault(declaration => !IsGenerated(declaration)) ?? declarations[0];
        return new ScannedModel
        {
            Name = type.ToDisplayString(),
            Library = library,
            IsInterface = type.TypeKind == TypeKind.Interface,
            Location = CodeScanner.ToCodeLocation(main.Identifier.GetLocation()),
            OwnLogic = declarations
                .Where(declaration => !IsGenerated(declaration))
                .SelectMany(declaration => declaration.Members)
                .Where(HasOwnCode)
                .Select(GetName)
                .Distinct()
                .ToList(),
        };
    }

    /// <summary>Counts the property types of all models, for each library.</summary>
    public static List<PropertyTypeCount> CountPropertyTypes(IReadOnlyDictionary<INamedTypeSymbol, ModelLibrary> models)
        => models
            .SelectMany(model => GetFieldProperties(model.Key, model.Value)
                .Select(property => (Library: model.Value, Name: GetTypeName(property, models), Resolved: IsResolved(property.Type))))
            .GroupBy(property => property)
            .Select(group => new PropertyTypeCount(group.Key.Library, group.Key.Name, group.Count(), group.Key.Resolved))
            .OrderBy(entry => entry.Library)
            .ThenByDescending(entry => entry.Count)
            .ThenBy(entry => entry.Type, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// The properties of a model that hold data of the item. A property that only calculates a value is left out.
    /// Synthesis models are different: their generated properties have code that reads the field.
    /// </summary>
    public static IEnumerable<IPropertySymbol> GetFieldProperties(INamedTypeSymbol type, ModelLibrary library)
        => type.GetMembers().OfType<IPropertySymbol>()
            .DistinctBy(property => property.Name) // The same class in two projects has every property twice.
            .Where(property =>
                property is { IsStatic: false, IsIndexer: false, IsOverride: false, ExplicitInterfaceImplementations.Length: 0 }
                && property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax syntax
                && !property.GetAttributes().Any(attribute => KnownLibraries.Is(
                    attribute.AttributeClass, "Glass.Mapper.Sc.Configuration.Attributes.SitecoreIgnoreAttribute"))
                && (!HasOwnCode(syntax)
                    || (library != ModelLibrary.Axlis
                        && (property.SetMethod != null || IsGenerated((TypeDeclarationSyntax)syntax.Parent!)))));

    /// <summary>The type of the elements when a type is a collection with one element type, otherwise <c>null</c>.</summary>
    public static ITypeSymbol? GetElementType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return array.ElementType;
        }

        if (type.SpecialType == SpecialType.System_String || type is not INamedTypeSymbol { TypeArguments.Length: 1 } named)
        {
            return null;
        }

        var isCollection = named.AllInterfaces.Append(named)
            .Any(candidate => candidate.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);
        return isCollection ? named.TypeArguments[0] : null;
    }

    /// <summary>Whether a type is declared as partial.</summary>
    public static bool IsPartial(TypeDeclarationSyntax declaration) => declaration.Modifiers.Any(SyntaxKind.PartialKeyword);

    private static string GetTypeName(IPropertySymbol property, IReadOnlyDictionary<INamedTypeSymbol, ModelLibrary> models)
    {
        bool IsModel(ITypeSymbol? type) => type is INamedTypeSymbol named && models.ContainsKey(named.OriginalDefinition);

        return IsModel(property.Type) ? "model"
            : IsModel(GetElementType(property.Type)) ? "list of models"
            : property.Type.ToDisplayString(TypeFormat);
    }

    private static bool IsResolved(ITypeSymbol type) => type switch
    {
        IErrorTypeSymbol => false,
        IArrayTypeSymbol array => IsResolved(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.All(IsResolved),
        _ => true,
    };

    private static IEnumerable<TypeDeclarationSyntax> GetDeclarations(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences
            .Select(reference => (TypeDeclarationSyntax)reference.GetSyntax())
            .OrderBy(declaration => declaration.SyntaxTree.FilePath, StringComparer.Ordinal)
            .ThenBy(declaration => declaration.SpanStart);

    private static bool IsGenerated(TypeDeclarationSyntax declaration)
    {
        var file = Path.GetFileName(declaration.SyntaxTree.FilePath);
        return file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)
            || declaration.SyntaxTree.GetRoot().GetLeadingTrivia().ToString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase)
            || declaration.AttributeLists
                .SelectMany(list => list.Attributes)
                .Any(attribute => attribute.Name.ToString().Split('.', ':')[^1] is "GeneratedCode" or "GeneratedCodeAttribute");
    }

    private static bool HasOwnCode(MemberDeclarationSyntax member) => member switch
    {
        ConstructorDeclarationSyntax constructor => constructor.ExpressionBody != null || constructor.Body?.Statements.Count > 0,
        BaseMethodDeclarationSyntax method => method.Body != null || method.ExpressionBody != null,
        PropertyDeclarationSyntax { ExpressionBody: { } body } => !ReadsAxlisField(body),
        BasePropertyDeclarationSyntax { AccessorList: { } accessors } =>
            accessors.Accessors.Any(accessor => accessor.Body != null || accessor.ExpressionBody != null) && !ReadsAxlisField(accessors),
        IndexerDeclarationSyntax { ExpressionBody: not null } => true,
        _ => false,
    };

    // public string Title => GetField<TextField>("Title");
    private static bool ReadsAxlisField(SyntaxNode body)
        => body.DescendantNodes().OfType<GenericNameSyntax>().Any(name => name.Identifier.ValueText == "GetField");

    private static string GetName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax @event => @event.Identifier.ValueText,
        IndexerDeclarationSyntax => "this[]",
        ConstructorDeclarationSyntax => "constructor",
        DestructorDeclarationSyntax => "finalizer",
        _ => "operator",
    };
}
