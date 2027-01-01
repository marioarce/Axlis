using Axlis.Migration.Converting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the properties and the own code of a model.</summary>
internal sealed class ModelReader(AttributeReader attributes, GlassMapReader maps)
{
    private static readonly SymbolDisplayFormat TypeFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    // Glass Mapper fills properties with these names from the item, unless an attribute says something else.
    // Besides the first three, these are the values of its SitecoreInfoType.
    private static readonly HashSet<string> ItemProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Parent", "Children",
        "NotSet", "ContentPath", "DisplayName", "FullPath", "Key", "ItemUri", "MediaUrl", "Path", "TemplateId", "TemplateName",
        "Url", "Version", "Name", "Language", "BaseTemplateIds", "OriginalLanguage", "OriginatorId",
    };

    /// <summary>Makes the report entry of a model.</summary>
    public ScannedModel Describe(INamedTypeSymbol type, IReadOnlyDictionary<INamedTypeSymbol, ModelLibrary> models, bool isAskedFor, ModelFinder finder)
    {
        var map = maps.Read(type);
        var library = models[type];
        var declarations = GetDeclarations(type).ToList();

        // The part that someone wrote is more useful than the generated one.
        var main = declarations.FirstOrDefault(declaration => !IsGenerated(declaration)) ?? declarations[0];
        return new ScannedModel
        {
            Name = type.ToDisplayString(),
            Library = library,
            IsInterface = type.TypeKind == TypeKind.Interface,
            Location = CodeScanner.ToCodeLocation(main.Identifier.GetLocation()),
            IsConverted = IsConverted(type),
            IsAskedFor = isAskedFor,
            ClassOf = finder.FoundByInterface.GetValueOrDefault(type)?.ToDisplayString(),
            SeveralClasses = finder.SeveralClasses.TryGetValue(type, out var several)
                ? several.Select(found => found.ToDisplayString()).ToList()
                : [],
            HasConvertedClass = type.TypeKind == TypeKind.Interface
                && InterfaceClasses.OwnClasses(type, models.Keys).Any(IsConverted),
            TemplateId = attributes.GetTemplateId(type) ?? map.TemplateId ?? GetTemplateIdOfInterface(type, finder),
            BaseModels = GetBaseTypes(type).Concat(type.AllInterfaces)
                .Select(parent => parent.OriginalDefinition)
                .Where(models.ContainsKey)
                .Select(parent => parent.ToDisplayString())
                .Distinct()
                .Order(StringComparer.Ordinal)
                .ToList(),
            HasUnknownBase = HasUnknownBase(type),
            Fields = GetFields(type, library, map),
            References = GetFieldProperties(type, library)
                .Select(property => (property.Name, Type: (GetElementType(property.Type) ?? property.Type).OriginalDefinition as INamedTypeSymbol))
                .Where(property => property.Type != null && models.ContainsKey(property.Type))
                .Select(property => new ScannedReference(property.Name, property.Type!.ToDisplayString(), property.Type.TypeKind == TypeKind.Interface))
                .OrderBy(reference => reference.Property, StringComparer.Ordinal)
                .ToList(),
            ReadsThroughBridge = declarations
                .SelectMany(declaration => declaration.Members.OfType<PropertyDeclarationSyntax>())
                .Any(ReadsThroughBridge),
            OwnLogic = declarations
                .Where(declaration => !IsGenerated(declaration))
                .SelectMany(declaration => declaration.Members)
                .Where(HasOwnCode)
                .Select(GetName)
                .Distinct()
                .ToList(),
        };
    }

    // Glass Mapper makes its object for the interface, so the ID that the interface has is the one of its class.
    // A class with an attribute of its own is used as it is, and its interfaces can stand for base templates.
    private string? GetTemplateIdOfInterface(INamedTypeSymbol type, ModelFinder finder)
    {
        if (type.GetAttributes().Any(attribute => KnownLibraries.LibraryOf(attribute.AttributeClass) == ModelLibrary.Glass))
        {
            return null;
        }

        var ids = finder.ClassOf
            .Where(found => SymbolEqualityComparer.Default.Equals(found.Value, type))
            .Select(found => attributes.GetTemplateId(found.Key) ?? maps.Read(found.Key).TemplateId)
            .OfType<string>()
            .Distinct()
            .ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    // A class below a converted class of the project is an Axlis class for the compiler. Its own properties are not
    // converted by that, and stay empty until someone changes them.
    internal static bool IsConverted(INamedTypeSymbol type)
    {
        if (!type.AllInterfaces.Any(parent => KnownLibraries.Is(parent, "Axlis.ORM.IExtendedItem")))
        {
            return false;
        }

        var isBelowOwnClass = type.TypeKind == TypeKind.Class && type.BaseType is { TypeKind: TypeKind.Class } parent
            && KnownLibraries.LibraryOf(parent) == null && parent.SpecialType != SpecialType.System_Object;
        if (!isBelowOwnClass || HasAttribute(type, "Axlis.ORM.Attributes.SitecoreTemplateAttribute"))
        {
            return true;
        }

        return !HasAttribute(type, "Glass.Mapper.Sc.Configuration.Attributes.SitecoreTypeAttribute")
            && !GetFieldProperties(type, ModelLibrary.Glass).Any(HasNoCode)
            // An override without code hides the getter of the converted class, and stays empty.
            && !type.GetMembers().OfType<IPropertySymbol>().Any(property => property.IsOverride && HasNoCode(property));
    }

    private static bool HasAttribute(INamedTypeSymbol type, string fullName)
        => type.GetAttributes().Any(attribute => KnownLibraries.Is(attribute.AttributeClass, fullName));

    private static bool HasNoCode(IPropertySymbol property)
        => !property.IsAbstract
            && property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax { ExpressionBody: null, AccessorList: { } accessors }
            && accessors.Accessors.All(accessor => accessor.Body == null && accessor.ExpressionBody == null);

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

    private List<ScannedField> GetFields(INamedTypeSymbol type, ModelLibrary library, GlassMap map)
    {
        // Derived types come first, because their attributes replace those of the base types.
        var owners = (type.TypeKind == TypeKind.Interface ? type.AllInterfaces : GetBaseTypes(type))
            .Prepend(type)
            .Where(owner => KnownLibraries.LibraryOf(owner) == null)
            .ToList();
        var fields = new List<ScannedField>();
        foreach (var property in owners.SelectMany(owner => GetFieldProperties(owner, library)).DistinctBy(property => property.Name))
        {
            if (map.Properties.TryGetValue(property.Name, out var mapped))
            {
                fields.AddRange(mapped == null ? [] : [mapped]);
                continue;
            }

            // Glass Mapper also reads the attribute that the property has in an interface of the class.
            var attribute = owners.Concat(type.AllInterfaces)
                .SelectMany(owner => owner.GetMembers(property.Name).OfType<IPropertySymbol>())
                .Select(AttributeReader.GetPropertyAttribute)
                .FirstOrDefault(found => found != null);
            var isFilledFromItem = attribute == null && library != ModelLibrary.Synthesis
                && IsItemProperty(property);
            if (isFilledFromItem || AttributeReader.IsFilledWithoutField(attribute))
            {
                continue;
            }

            var (name, id) = attribute == null ? default : attributes.GetField(attribute);
            fields.Add(new ScannedField(property.Name, name, id));
        }

        return fields.OrderBy(field => field.Property, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether Glass Mapper fills a property without an attribute from the item itself, and not from a field.</summary>
    public static bool IsItemProperty(IPropertySymbol property) => ItemProperties.Contains(property.Name) || IsItem(property);

    private static bool IsItem(IPropertySymbol property)
        => property.Name.Equals("Item", StringComparison.OrdinalIgnoreCase)
            && property.Type.ToDisplayString(TypeFormat) == "Sitecore.Data.Items.Item";

    private static IEnumerable<INamedTypeSymbol> GetBaseTypes(INamedTypeSymbol type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            yield return parent;
        }
    }

    private static bool HasUnknownBase(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Interface
            ? type.AllInterfaces.Any(parent => parent is IErrorTypeSymbol)
            : GetBaseTypes(type).Any(parent => parent is IErrorTypeSymbol && !LooksLikeInterface(parent.Name));

    // The compiler takes an unknown first type for the base class. An interface adds no property, because the class
    // has to declare them itself.
    private static bool LooksLikeInterface(string name) => name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]);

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

    /// <summary>The parts of a type, in a fixed order.</summary>
    public static IEnumerable<TypeDeclarationSyntax> GetDeclarations(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences
            .Select(reference => (TypeDeclarationSyntax)reference.GetSyntax())
            .OrderBy(declaration => declaration.SyntaxTree.FilePath, StringComparer.Ordinal)
            .ThenBy(declaration => declaration.SpanStart);

    /// <summary>Whether the code of a property calls <c>GlassBridge.Read</c>.</summary>
    public static bool ReadsThroughBridge(PropertyDeclarationSyntax property)
        => property.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(IsBridgeRead);

    /// <summary>Whether a call is one of <c>GlassBridge.Read</c>.</summary>
    public static bool IsBridgeRead(InvocationExpressionSyntax call)
        => call.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "Read" } } access
            && access.Expression.ToString().Split('.')[^1] == "GlassBridge";

    /// <summary>Whether a program wrote a part of a type.</summary>
    public static bool IsGenerated(TypeDeclarationSyntax declaration)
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

    /// <summary>Whether a member has code that someone wrote.</summary>
    public static bool HasOwnCode(MemberDeclarationSyntax member) => member switch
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
