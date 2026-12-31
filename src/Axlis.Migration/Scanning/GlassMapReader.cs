using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>What a <c>SitecoreGlassMap&lt;T&gt;</c> of the project says about its model.</summary>
/// <param name="TemplateId">The template ID.</param>
/// <param name="Properties">The properties that the map names. One that is not filled from a field has the value <c>null</c>.</param>
internal sealed record GlassMap(string? TemplateId, IReadOnlyDictionary<string, ScannedField?> Properties)
{
    /// <summary>The methods of the map that say more than which field a property reads.</summary>
    public IReadOnlyList<string> OtherRules { get; init; } = [];
}

/// <summary>
/// Reads the maps that configure Glass Mapper in code instead of with attributes, such as
/// <c>config.Field(x => x.Title).FieldName("Main Title")</c>.
/// </summary>
internal sealed class GlassMapReader(IEnumerable<INamedTypeSymbol> declaredTypes, ValueReader values)
{
    private static readonly GlassMap Empty = new(null, new Dictionary<string, ScannedField?>());

    // The methods of a map for properties that are filled from the item and not from a field.
    private static readonly HashSet<string> OtherSources =
        ["Children", "Delegate", "Id", "Ignore", "Info", "Item", "Linked", "Node", "Parent", "Query", "Self"];

    private static readonly HashSet<string> FieldRules =
        ["Map", "AutoMap", "Type", "TemplateId", "Field", "FieldName", "FieldId", "ImportMap", "Ignore"];

    private readonly ILookup<ISymbol?, INamedTypeSymbol> _mapClasses = declaredTypes
        .Select(type => (Class: type, Model: GetModel(type)))
        .Where(map => map.Model != null)
        .ToLookup(map => map.Model, map => map.Class, SymbolEqualityComparer.Default);

    /// <summary>Reads the map of a model. A model without a map gets an empty one.</summary>
    public GlassMap Read(INamedTypeSymbol model) => Read(model, []);

    private GlassMap Read(INamedTypeSymbol model, HashSet<string> visited)
    {
        var mapClass = _mapClasses[model].FirstOrDefault();
        if (mapClass == null || !visited.Add(model.ToDisplayString()))
        {
            return Empty;
        }

        string? templateId = null;
        var properties = new Dictionary<string, ScannedField?>(StringComparer.Ordinal);
        var calls = mapClass.DeclaringSyntaxReferences
            .SelectMany(reference => reference.GetSyntax().DescendantNodes())
            .OfType<InvocationExpressionSyntax>()
            .ToList();
        foreach (var call in calls)
        {
            var name = GetMethodName(call);
            if (name == "TemplateId" && call.ArgumentList.Arguments is [var id])
            {
                templateId ??= values.Read(id.Expression);
            }
            else if (name == "Field" && GetProperty(call) is { } property)
            {
                properties[property] = new ScannedField(property, FindInChain(call, "FieldName"), FindInChain(call, "FieldId"));
            }
            else if (OtherSources.Contains(name) && GetProperty(call) is { } other)
            {
                properties[other] = null;
            }
        }

        // ImportMap<IBase>() takes over the properties of another map, but not its template.
        foreach (var imported in calls.Where(call => GetMethodName(call) == "ImportMap").SelectMany(call => FindImported(mapClass, call)))
        {
            foreach (var (property, field) in Read(imported, visited).Properties)
            {
                properties.TryAdd(property, field);
            }
        }

        var otherRules = calls.Select(GetMethodName).Where(name => name.Length > 0 && name != "nameof" && !FieldRules.Contains(name))
            .Distinct().Order(StringComparer.Ordinal).ToList();
        return new GlassMap(templateId, properties) { OtherRules = otherRules };
    }

    private IEnumerable<INamedTypeSymbol> FindImported(INamedTypeSymbol mapClass, InvocationExpressionSyntax call)
        => GetName(call) is GenericNameSyntax { TypeArgumentList.Arguments: [var type] } && values.GetTypeOf(type) is { } model
            && !SymbolEqualityComparer.Default.Equals(model, GetModel(mapClass))
            ? [model]
            : [];

    private static INamedTypeSymbol? GetModel(INamedTypeSymbol type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            if (KnownLibraries.Is(parent, "Glass.Mapper.Sc.Maps.SitecoreGlassMap"))
            {
                return parent.TypeArguments[0].OriginalDefinition as INamedTypeSymbol;
            }
        }

        return null;
    }

    private static SimpleNameSyntax? GetName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name,
        SimpleNameSyntax name => name,
        _ => null,
    };

    private static string GetMethodName(InvocationExpressionSyntax call) => GetName(call)?.Identifier.ValueText ?? string.Empty;

    // The "Title" of x => x.Title
    private static string? GetProperty(InvocationExpressionSyntax call)
        => call.ArgumentList.Arguments is [{ Expression: LambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax member } }, ..]
            ? member.Name.Identifier.ValueText
            : null;

    // The value in .Field(...).Setting(...).FieldName("Main Title")
    private string? FindInChain(InvocationExpressionSyntax start, string method)
    {
        for (var call = start; call.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next }; call = next)
        {
            if (GetMethodName(next) == method && next.ArgumentList.Arguments is [var argument])
            {
                return values.Read(argument.Expression);
            }
        }

        return null;
    }
}
