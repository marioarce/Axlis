using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the names and IDs that the attributes of a model have.</summary>
internal sealed class AttributeReader(ValueReader values)
{
    private const string GlassAttributes = "Glass.Mapper.Sc.Configuration.Attributes.";

    /// <summary>
    /// The template ID in the code of a model. If the value is not in the scanned code, this is the expression.
    /// </summary>
    public string? GetTemplateId(INamedTypeSymbol type)
    {
        if (ReadTemplateId(type) is { } id)
        {
            return id;
        }

        // Synthesis has the ID on the interface that it generates for the class. In a Glass Mapper project, the
        // interface of the same name says the same. Other interfaces can stand for base templates.
        var ids = type.TypeKind == TypeKind.Interface ? [] : type.Interfaces
            .Where(parent => parent.Name == "I" + type.Name || GetAttribute(parent, KnownLibraries.SynthesisTemplate) != null)
            .Select(ReadTemplateId)
            .OfType<string>()
            .Distinct()
            .ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <summary>Whether Glass Mapper fills a property from something other than a field, because an attribute says so.</summary>
    public static bool IsFilledWithoutField(AttributeData? attribute)
        => attribute != null && !KnownLibraries.Is(attribute.AttributeClass, GlassAttributes + "SitecoreFieldAttribute");

    /// <summary>The attribute that tells Glass Mapper how to fill a property.</summary>
    public static AttributeData? GetPropertyAttribute(IPropertySymbol property)
        => property.GetAttributes().FirstOrDefault(attribute => KnownLibraries.LibraryOf(attribute.AttributeClass) == ModelLibrary.Glass);

    /// <summary>The field name and the field ID of <c>[SitecoreField]</c>.</summary>
    public (string? Name, string? Id) GetField(AttributeData attribute)
    {
        // new SitecoreFieldAttribute(fieldName) or new SitecoreFieldAttribute(fieldId, fieldType, ...)
        var isId = GetPositional(attribute).Count > 1;
        return (
            GetArgument(attribute, "FieldName", "fieldName", isId ? null : 0),
            GetArgument(attribute, "FieldId", "fieldId", isId ? 0 : null));
    }

    /// <summary>
    /// The settings of an attribute that have a name, with their code. The value of <c>[SitecoreInfo]</c> has the
    /// name <c>Type</c>, also without one.
    /// </summary>
    public static IEnumerable<(string Name, ExpressionSyntax Value)> GetSettings(AttributeData attribute)
        => GetArguments(attribute)
            .Select(argument => (
                Name: argument.NameEquals?.Name.Identifier.ValueText ?? argument.NameColon?.Name.Identifier.ValueText
                    ?? (KnownLibraries.Is(attribute.AttributeClass, GlassAttributes + "SitecoreInfoAttribute") ? "Type" : string.Empty),
                Value: argument.Expression))
            .Where(argument => argument.Name.Length > 0);

    private string? ReadTemplateId(INamedTypeSymbol type)
        => GetAttribute(type, GlassAttributes + "SitecoreTypeAttribute") is { } glass ? GetArgument(glass, "TemplateId", "templateId", 1)
            : GetAttribute(type, KnownLibraries.SynthesisTemplate) is { } synthesis ? GetArgument(synthesis, "TemplateId", "templateId", 0)
            : GetAttribute(type, "Axlis.ORM.Attributes.SitecoreTemplateAttribute") is { } axlis ? GetArgument(axlis, "TemplateId", "templateId", 0)
            : null;

    private static AttributeData? GetAttribute(ISymbol symbol, string fullName)
        => symbol.GetAttributes().FirstOrDefault(attribute => KnownLibraries.Is(attribute.AttributeClass, fullName));

    private static List<AttributeArgumentSyntax> GetPositional(AttributeData attribute)
        => GetArguments(attribute).Where(argument => argument.NameEquals == null && argument.NameColon == null).ToList();

    private static IEnumerable<AttributeArgumentSyntax> GetArguments(AttributeData attribute)
        => ((AttributeSyntax)attribute.ApplicationSyntaxReference!.GetSyntax()).ArgumentList?.Arguments ?? [];

    // The arguments are read from the code, because the known libraries declare the attributes without them.
    private string? GetArgument(AttributeData attribute, string property, string parameter, int? position)
    {
        var argument = GetArguments(attribute).FirstOrDefault(candidate =>
            candidate.NameEquals?.Name.Identifier.ValueText == property || candidate.NameColon?.Name.Identifier.ValueText == parameter);
        argument ??= position is { } index ? GetPositional(attribute).ElementAtOrDefault(index) : null;
        return argument == null ? null : values.Read(argument.Expression);
    }
}
