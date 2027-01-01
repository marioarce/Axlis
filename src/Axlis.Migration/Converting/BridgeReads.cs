using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>
/// Looks at a converted class again. A property that still asks Glass Mapper for its value gets the Axlis form, when
/// there is one now.
/// </summary>
internal static class BridgeReads
{
    /// <summary>The properties of a class that call the bridge.</summary>
    public static IEnumerable<(ClassDeclarationSyntax Part, PropertyDeclarationSyntax Property)> Find(INamedTypeSymbol type)
        => ModelReader.GetDeclarations(type)
            .OfType<ClassDeclarationSyntax>()
            .SelectMany(part => part.Members.OfType<PropertyDeclarationSyntax>()
                .Where(ModelReader.ReadsThroughBridge)
                .Select(property => (part, property)));

    /// <summary>Makes the changes of a converted class. Properties without an Axlis form stay as they are.</summary>
    public static ClassPlan Check(ConversionContext context, INamedTypeSymbol type)
    {
        var plan = new ClassPlan { Type = type };
        var entry = context.Mapping.Models.FirstOrDefault(model => model.Model == type.ToDisplayString());
        var templateId = Guid.TryParse(context.Code.Attributes.GetTemplateId(type), out var id) ? id : entry?.TemplateId;
        var fields = templateId is { } template ? context.Catalog.GetAllFields(template) : [];
        var edits = new List<(ClassDeclarationSyntax Part, PropertyEdit Edit)>();
        foreach (var (part, syntax) in Find(type))
        {
            var property = (IPropertySymbol)context.ModelOf(syntax.SyntaxTree).GetDeclaredSymbol(syntax)!;
            var name = property.Name;
            void Stays(string reason) => plan.Notes.Add(new ConversionNote(
                CodeScanner.ToCodeLocation(syntax.Identifier.GetLocation()), $"'{name}' still asks Glass Mapper: {reason}"));

            var attribute = property.GetAttributes()
                .FirstOrDefault(found => KnownLibraries.Is(found.AttributeClass, "Axlis.ORM.Attributes.SitecoreFieldAttribute"));
            var written = attribute == null ? default : context.Code.Attributes.GetField(attribute);
            var field = Guid.TryParse(written.Id, out var fieldId)
                ? fields.FirstOrDefault(candidate => candidate.Id == fieldId)
                : fields.FirstOrDefault(candidate => candidate.Name.Equals(written.Name, StringComparison.OrdinalIgnoreCase));
            if (field == null)
            {
                Stays("the catalog does not have its field.");
                continue;
            }

            var reader = FieldReader.Create(
                property.Type, field, false, new PlainNames(context, type), syntax.Type.ToString(), context.ReadFieldType(field));
            if (reader.Problem != null)
            {
                Stays(reader.Problem);
            }
            else if (reader.UsesBridge)
            {
                Stays("Axlis.ORM has no form for its type yet.");
            }
            else if (!IsAsWritten(syntax) || ClassEditor.FindProblem(syntax) != null)
            {
                Stays("its code was changed by hand, so replace the call yourself.");
            }
            else
            {
                edits.Add((part, new PropertyEdit(syntax, field, reader) { IsAgain = true }));
            }
        }

        plan.Edits.AddRange(edits.GroupBy(edit => edit.Part).Select(part => new ClassEdit(
            part.Key, null, null, null, part.Select(edit => edit.Edit).ToList(), [])));
        return plan;
    }

    // Whether the property has exactly the code that 'convert' writes, apart from spaces.
    private static bool IsAsWritten(PropertyDeclarationSyntax property)
    {
        var call = property.DescendantNodes().OfType<InvocationExpressionSyntax>().First(ModelReader.IsBridgeRead);
        var setter = property.AccessorList?.Accessors.FirstOrDefault(accessor => !accessor.IsKind(SyntaxKind.GetAccessorDeclaration));
        var body = PropertyBody.Write(
            property.Type.ToString(),
            new FieldReader(call.ToString(), KeepsObject: true),
            setter == null ? null : string.Concat(setter.Modifiers.Select(modifier => modifier.Text + " ")) + setter.Keyword.Text,
            string.Empty,
            "    ",
            "\n");
        var expected = (PropertyDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration($"{property.Type} P{body}")!;
        return property.AccessorList != null
            && SyntaxFactory.AreEquivalent(property.AccessorList, expected.AccessorList)
            && call.ToString().EndsWith($".Read<{property.Type}>(this)", StringComparison.Ordinal);
    }
}
