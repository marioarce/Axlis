using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>What has to change in one class, or why it cannot change.</summary>
internal sealed class ClassPlan
{
    public required INamedTypeSymbol Type { get; init; }

    public List<ConversionNote> Reasons { get; } = [];

    public List<ConversionNote> Notes { get; } = [];

    public List<ClassEdit> Edits { get; } = [];
}

/// <summary>Decides for one class whether it can be converted, with the classes that are converted together with it.</summary>
internal sealed class ClassCheck
{
    private const string GlassAttributes = "Glass.Mapper.Sc.Configuration.Attributes.";

    // The settings of [SitecoreType] that a converted class needs no equivalent for.
    private static readonly HashSet<string> DroppedSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        "TemplateId", "AutoMap", "CodeFirst", "TemplateName", "Name", "DisplayName", "Icon",
    };

    // The members that every converted class has, from BaseItem and ExtendedItem.
    private static readonly HashSet<string> ItemMembers =
        ["Id", "Name", "Path", "Axes", "RawInnerItem", "SetInnerItem", "GetField", "GetCacheKeyValue", "SetOverride", "TryGetOverride"];

    private static readonly HashSet<string> SerializerAttributes =
        ["DataContract", "DataMember", "JsonConverter", "JsonIgnore", "JsonObject", "JsonProperty", "JsonPropertyName", "Serializable"];

    private readonly ConversionContext _context;
    private readonly ClassPlan _plan;
    private readonly INamedTypeSymbol _type;
    private readonly List<ClassDeclarationSyntax> _parts;

    private ClassCheck(ConversionContext context, INamedTypeSymbol type)
    {
        _context = context;
        _type = type;
        _plan = new ClassPlan { Type = type };
        _parts = ModelReader.GetDeclarations(type).OfType<ClassDeclarationSyntax>().ToList();
    }

    public static ClassPlan Check(ConversionContext context, INamedTypeSymbol type, MappedModel entry)
    {
        var check = new ClassCheck(context, type);
        check.Run(entry);
        return check._plan;
    }

    private void Run(MappedModel entry)
    {
        var main = _parts.FirstOrDefault(part => !ModelReader.IsGenerated(part)) ?? _parts.FirstOrDefault();
        if (main == null)
        {
            Block(_type.Locations[0], "Only classes can be converted, not records or structs.");
            return;
        }

        var place = main.Identifier.GetLocation();
        if (_type.DeclaringSyntaxReferences.Length > 1 && !_parts.All(ModelReader.IsPartial))
        {
            Block(place, "The class is declared more than once, maybe in different projects.");
        }

        if (_context.Catalog.FindTemplate(entry.TemplateId!.Value) is not { } template)
        {
            Block(place, $"The catalog does not have the template '{entry.Template}'. Run 'axlis migrate map' again.");
            return;
        }

        CheckClassRules(place);
        CheckDerivedClasses(place);
        CheckDirectives();
        var (baseName, oldBase) = FindBaseClass(place, out var replacement);
        var fields = _context.Catalog.GetAllFields(template.Id);

        var allRemoved = new List<PropertyDeclarationSyntax>();
        foreach (var part in _parts)
        {
            var properties = new List<PropertyEdit>();
            var removed = new List<PropertyDeclarationSyntax>();
            var unmapped = new List<PropertyDeclarationSyntax>();
            foreach (var property in part.Members.OfType<PropertyDeclarationSyntax>())
            {
                CheckProperty(property, fields, template.Id, replacement, properties, removed, unmapped);
            }

            allRemoved.AddRange(removed);

            CheckConstructors(part);
            NoteSerializers(part);
            var named = oldBase == null ? null : part.BaseList?.Types.FirstOrDefault(type => IsBaseClass(type));
            var changesBase = baseName != null && (named != null || (oldBase == null && part == main));
            if (part == main || changesBase || properties.Count > 0 || removed.Count > 0 || unmapped.Count > 0)
            {
                _plan.Edits.Add(new ClassEdit(
                    part, part == main ? template.Id : null, changesBase ? baseName : null, named, properties, removed, unmapped));
            }
        }

        CheckBrackets();
        if (replacement != null && oldBase != null && !SymbolEqualityComparer.Default.Equals(replacement, oldBase))
        {
            CheckOverrides(oldBase, replacement, allRemoved);
        }

        foreach (var member in _context.Code.Report.Models.First(model => model.Name == _type.ToDisplayString()).OwnLogic)
        {
            Note(place, $"'{member}' has code of its own. It did not change.");
        }
    }

    // The brackets of an attribute are written again, and a removed property goes as a whole.
    private void CheckBrackets()
    {
        foreach (var edit in _plan.Edits)
        {
            var lists = ClassEditor.GetOldAttributes(edit, _context.ModelOf(edit.Syntax.SyntaxTree))
                .Select(attribute => (AttributeListSyntax)attribute.Parent!)
                .Distinct();
            foreach (var list in lists)
            {
                if (ClassEditor.FindProblem(list) is { } problem)
                {
                    Block(list.GetLocation(), problem);
                }
            }

            foreach (var property in edit.Removed)
            {
                if (property.DescendantTrivia().Any(trivia => trivia.SpanStart > property.SpanStart && trivia.Span.End < property.Span.End
                    && (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))))
                {
                    Block(property.Identifier.GetLocation(), $"There is a comment inside '{property.Identifier.ValueText}', which is removed, and the comment would be lost.");
                }
            }
        }
    }

    // Only one branch of a condition is read, so the others would keep their old properties.
    private void CheckDirectives()
    {
        foreach (var part in _parts)
        {
            var directive = part.DescendantTrivia().FirstOrDefault(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)
                && trivia.SpanStart > part.OpenBraceToken.SpanStart && trivia.SpanStart < part.CloseBraceToken.Span.End);
            if (directive != default)
            {
                Block(directive.GetLocation(), "There is an '#if' inside the class, and only one of its branches would be converted.");
            }
        }
    }

    // An override needs a member to override in the new base class as well.
    private void CheckOverrides(INamedTypeSymbol oldBase, INamedTypeSymbol replacement, List<PropertyDeclarationSyntax> removed)
    {
        var oldChain = BaseTypes(_type)
            .Where(type => type.SpecialType != SpecialType.System_Object && !_context.Code.Models.ContainsKey(type)
                || SymbolEqualityComparer.Default.Equals(type, oldBase.OriginalDefinition))
            .ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
        var gone = removed.Select(property => property.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        foreach (var member in _type.GetMembers().Where(member => member.IsOverride && !member.IsImplicitlyDeclared))
        {
            var overridden = member switch
            {
                IPropertySymbol property => property.OverriddenProperty,
                IMethodSymbol { MethodKind: MethodKind.Ordinary } method => method.OverriddenMethod,
                IEventSymbol @event => @event.OverriddenEvent,
                _ => (ISymbol?)null,
            };
            if (overridden == null || !oldChain.Contains(overridden.ContainingType.OriginalDefinition) || gone.Contains(member.Name))
            {
                continue;
            }

            if (!CanOverride(replacement, member))
            {
                Block(member.Locations[0], $"'{member.Name}' overrides a member that '{replacement.ToDisplayString()}' does not have as virtual.");
            }
        }
    }

    private static bool CanOverride(INamedTypeSymbol replacement, ISymbol member)
    {
        for (var type = replacement; type != null; type = type.BaseType)
        {
            var found = type.GetMembers(member.Name).FirstOrDefault(candidate => candidate.Kind == member.Kind
                && (candidate is not IMethodSymbol method || method.Parameters.Select(parameter => parameter.Type.ToDisplayString())
                    .SequenceEqual(((IMethodSymbol)member).Parameters.Select(parameter => parameter.Type.ToDisplayString()))));
            if (found != null)
            {
                return (found.IsVirtual || found.IsAbstract || found.IsOverride) && !found.IsSealed;
            }
        }

        return false;
    }

    private bool IsBaseClass(BaseTypeSyntax type)
        => _context.ModelOf(type.SyntaxTree).GetTypeInfo(type.Type).Type is { } found
            && SymbolEqualityComparer.Default.Equals(found, _type.BaseType);

    private void CheckClassRules(Location place)
    {
        var other = _type.GetAttributes()
            .Where(attribute => KnownLibraries.LibraryOf(attribute.AttributeClass) == ModelLibrary.Glass
                && !KnownLibraries.Is(attribute.AttributeClass, GlassAttributes + "SitecoreTypeAttribute"))
            .Select(attribute => attribute.AttributeClass!.Name);
        foreach (var name in other)
        {
            Block(place, $"'[{name}]' on the class has no equivalent yet.");
        }

        foreach (var setting in FindOtherSettings())
        {
            Block(place, $"'[SitecoreType]' has the setting '{setting}', which the converted class would not have.");
        }

        var map = _context.ReadMap(_type);
        foreach (var rule in map.OtherRules)
        {
            Block(place, $"The map of the class has '{rule}', which cannot be converted.");
        }
    }

    // The settings are read from the code, because the known libraries declare the attribute without them. The
    // values without a name are the template ID and whether the class is for code first.
    private IEnumerable<string> FindOtherSettings()
        => _type.GetAttributes()
            .Where(attribute => KnownLibraries.Is(attribute.AttributeClass, GlassAttributes + "SitecoreTypeAttribute"))
            .Select(attribute => (AttributeSyntax)attribute.ApplicationSyntaxReference!.GetSyntax())
            .SelectMany(attribute => attribute.ArgumentList?.Arguments ?? [])
            .Select(argument => argument.NameEquals?.Name.Identifier.ValueText ?? argument.NameColon?.Name.Identifier.ValueText)
            .OfType<string>()
            .Where(name => !DroppedSettings.Contains(name));

    // A derived class gets the base of the converted class, but its properties stay as they are.
    private void CheckDerivedClasses(Location place)
    {
        var open = _context.Code.Models.Keys
            .Where(model => model.TypeKind == TypeKind.Class
                && BaseTypes(model).Contains(_type, SymbolEqualityComparer.Default)
                && !_context.IsConverted(model))
            .Select(model => model.ToDisplayString())
            .Order(StringComparer.Ordinal)
            .ToList();
        if (open.Count > 0)
        {
            Block(place, $"These classes derive from it and are not converted with it, so their properties would stay empty: {string.Join(", ", open)}. Convert them together.");
        }
    }

    // Gets the name to write and the old one to replace, and the class from which the members come.
    private (string? Name, INamedTypeSymbol? Old) FindBaseClass(Location place, out INamedTypeSymbol? replacement)
    {
        replacement = null;
        var parent = _type.BaseType;
        var model = _context.ModelOf(_parts[0].SyntaxTree);
        if (parent == null || parent.SpecialType == SpecialType.System_Object
            || (parent is IErrorTypeSymbol && parent.Name.Length > 1 && parent.Name[0] == 'I' && char.IsUpper(parent.Name[1])))
        {
            return ("ExtendedItem", null);
        }

        var name = parent.OriginalDefinition.ToDisplayString();
        if (_context.Mapping.BaseClasses.FirstOrDefault(entry => entry.From == name) is { } entry)
        {
            replacement = _context.FindType(entry.To);
            if (replacement == null)
            {
                Block(place, $"'baseClasses' names '{entry.To}', but the folder does not have this class.");
                return (null, parent);
            }

            if (parent.IsGenericType || replacement.IsGenericType)
            {
                Block(place, $"'{name}' is generic, and a generic base class cannot be replaced yet. Give the class a base class without type parameters.");
                return (null, parent);
            }

            if (!replacement.AllInterfaces.Any(type => KnownLibraries.Is(type, "Axlis.ORM.IExtendedItem")))
            {
                Block(place, $"'{entry.To}' has to derive from 'ExtendedItem'.");
            }

            var implemented = replacement.AllInterfaces;
            var missing = parent.AllInterfaces
                .Where(type => KnownLibraries.LibraryOf(type) == null && !implemented.Contains(type, SymbolEqualityComparer.Default))
                .ToList();
            foreach (var type in missing)
            {
                Block(place, $"'{entry.To}' has to implement '{type.ToDisplayString()}', as '{name}' does.");
            }

            var position = _parts[0].SpanStart;
            return (replacement.ToMinimalDisplayString(model, position), parent);
        }

        if (_context.Code.Models.ContainsKey(parent.OriginalDefinition))
        {
            if (_context.IsConverted(parent.OriginalDefinition))
            {
                replacement = parent;
            }
            else if (_context.Mapping.Models.Any(model => model.Model == name && model.State is MappingState.Matched or MappingState.Confirmed))
            {
                Block(place, $"Its base class '{name}' is not converted and not in this run.");
            }
            else
            {
                Block(place, $"Its base class '{name}' has no template. If it is a base class of your own, {ReplaceBase(name)}");
            }

            return (null, parent);
        }

        Block(place, parent is IErrorTypeSymbol
            ? $"The folder does not have its base class '{parent.Name}'."
            : $"Its base class '{name}' needs a new one. To do that, {ReplaceBase(name)}");
        return (null, parent);
    }

    private static string ReplaceBase(string name)
        => $"write its replacement, and add {{ \"from\": \"{name}\", \"to\": \"...\" }} to 'baseClasses' in the mapping file.";

    private void CheckProperty(
        PropertyDeclarationSyntax syntax,
        IReadOnlyList<CatalogField> fields,
        Guid templateId,
        INamedTypeSymbol? replacement,
        List<PropertyEdit> properties,
        List<PropertyDeclarationSyntax> removed,
        List<PropertyDeclarationSyntax> unmapped)
    {
        var model = _context.ModelOf(syntax.SyntaxTree);
        var property = (IPropertySymbol)model.GetDeclaredSymbol(syntax)!;
        var place = syntax.Identifier.GetLocation();
        if (property.IsStatic || syntax.ExplicitInterfaceSpecifier != null)
        {
            return;
        }

        // An override without its own attribute has the one of the property that it overrides.
        var attribute = Overridden(property).Select(AttributeReader.GetPropertyAttribute).FirstOrDefault(found => found != null)
            ?? _type.AllInterfaces.SelectMany(type => type.GetMembers(property.Name).OfType<IPropertySymbol>())
                .Select(AttributeReader.GetPropertyAttribute)
                .FirstOrDefault(found => found != null);
        var isMapped = _context.ReadMap(_type).Properties.TryGetValue(property.Name, out var mapped);
        // An abstract property has no body to change. Both lose their Glass Mapper attributes.
        if ((isMapped && mapped == null) || Is(attribute, "SitecoreIgnoreAttribute") || property.IsAbstract)
        {
            unmapped.Add(syntax);
            return;
        }

        if (ModelReader.HasOwnCode(syntax))
        {
            // Glass Mapper sets every property that has a setter.
            if (property.SetMethod != null)
            {
                Block(place, $"'{property.Name}' has code and a setter. Glass Mapper sets it, and a converted class would not.");
            }

            return;
        }

        var isField = isMapped || Is(attribute, "SitecoreFieldAttribute");
        var isFromItem = !isField && (attribute != null || ModelReader.IsItemProperty(property));
        if (isFromItem)
        {
            CheckItemProperty(syntax, property, attribute, replacement, removed);
            return;
        }

        var name = mapped?.FieldName;
        var id = mapped?.FieldId;
        var readsStoredText = false;
        if (Is(attribute, "SitecoreFieldAttribute"))
        {
            var written = _context.Code.Attributes.GetField(attribute!);
            (name, id) = (name ?? written.Name, id ?? written.Id);
            foreach (var (setting, value) in AttributeReader.GetSettings(attribute!))
            {
                if (setting is "Setting" && value.ToString().EndsWith(".RichTextRaw", StringComparison.Ordinal))
                {
                    readsStoredText = true;
                }
                else if (setting is not ("FieldName" or "FieldId" or "fieldName" or "fieldId" or "FieldType" or "fieldType"))
                {
                    Block(place, $"'{property.Name}' has the setting '{setting}', which cannot be converted.");
                    return;
                }
            }
        }

        var field = id != null
            ? fields.FirstOrDefault(candidate => Guid.TryParse(id, out var parsed) && candidate.Id == parsed)
            : fields.FirstOrDefault(candidate => candidate.Name.Equals(name ?? property.Name, StringComparison.OrdinalIgnoreCase));
        if (field == null)
        {
            // A field of Sitecore itself is in the standard template, so for it that template counts too.
            var isStandard = (name ?? property.Name).StartsWith("__", StringComparison.Ordinal);
            if (isStandard ? _context.Catalog.GetMissingBaseTemplateIds(templateId).Count > 0 : _context.Catalog.IsIncomplete(templateId))
            {
                Block(place, $"The field of '{property.Name}' is not there, and the catalog lacks base templates. Export the catalog again.");
            }
            else if (isField)
            {
                Block(place, $"The template has no field '{id ?? name ?? property.Name}' for '{property.Name}'.");
            }
            else
            {
                Note(place, $"'{property.Name}' is no field of the template. It did not change, and nothing fills it.");
            }

            return;
        }

        var reader = FieldReader.Create(property.Type, field, readsStoredText, new PlainNames(_context, _type), syntax.Type.ToString());
        var problem = reader.Problem ?? ClassEditor.FindProblem(syntax);
        if (problem == null && reader.UsesBridge && property.DeclaredAccessibility != Accessibility.Public)
        {
            problem = "It has to be public, because Glass Mapper makes its value and the bridge knows public properties only.";
        }

        if (problem != null)
        {
            Block(place, $"'{property.Name}': {problem}");
            return;
        }

        var hides = !syntax.Modifiers.Any(modifier => modifier.ValueText == "override");
        var hidden = hides ? FindMember(BaseTypes(_type).Take(1).Select(parent => replacement ?? parent).FirstOrDefault(), property.Name) : null;
        if (hidden != null)
        {
            Block(place, $"'{property.Name}' hides the property of '{hidden.ContainingType.Name}', and both would keep their value under the same name.");
        }

        if (syntax.Initializer != null)
        {
            Note(place, $"The initial value of '{property.Name}' was removed. Glass Mapper always replaced it.");
        }

        if (reader.UsesBridge)
        {
            var why = FieldTypes.GetKind(field.Type) == FieldKind.Other && ModelReader.GetElementType(property.Type) != null
                ? $" Axlis.ORM does not know the type '{field.Type}' of the field '{field.Name}'."
                : string.Empty;
            Note(place, $"Glass Mapper goes on to make the value of '{property.Name}'.{why}");
        }

        properties.Add(new PropertyEdit(syntax, field, reader, hides && ItemMembers.Contains(property.Name))
        {
            ReadsStoredText = readsStoredText,
        });
    }

    // Glass Mapper fills these from the item. The new base class has to do the same.
    private void CheckItemProperty(
        PropertyDeclarationSyntax syntax,
        IPropertySymbol property,
        AttributeData? attribute,
        INamedTypeSymbol? replacement,
        List<PropertyDeclarationSyntax> removed)
    {
        var place = syntax.Identifier.GetLocation();
        if (Is(attribute, "SitecoreChildrenAttribute") || property.Name.Equals("Children", StringComparison.OrdinalIgnoreCase))
        {
            Block(place, $"'{property.Name}' holds the children. Use 'Axes.GetChildren<T>()', which returns only items of the template of 'T', while Glass Mapper returns all children.");
            return;
        }

        var meaning = attribute == null ? property.Name
            : Is(attribute, "SitecoreIdAttribute") ? "Id"
            : Is(attribute, "SitecoreParentAttribute") ? "Parent"
            : Is(attribute, "SitecoreInfoAttribute")
                ? AttributeReader.GetSettings(attribute).Where(setting => setting.Name is "Type" or "type")
                    .Select(setting => setting.Value.ToString().Split('.')[^1]).FirstOrDefault()
                : null;
        if (meaning == null || (attribute != null && AttributeReader.GetSettings(attribute).Any(setting => setting.Name is not ("Type" or "type"))))
        {
            Block(place, $"'[{attribute!.AttributeClass!.Name}]' on '{property.Name}' has no equivalent yet.");
            return;
        }

        var type = property.Type.ToDisplayString(NullableFlowState.None);
        var member = FindMember(replacement, property.Name);
        var fits = member != null
            ? member.DeclaredAccessibility == Accessibility.Public
                && member.Type.ToDisplayString(NullableFlowState.None) == type
                && (property.SetMethod == null || member.SetMethod != null)
            : property.Name is "Id" or "Name" or "Path" && type.TrimEnd('?') == "string" && property.SetMethod == null;
        // Code that sets the property today has to reach the new setter.
        if (fits && property.SetMethod is { } old && member?.SetMethod is { } replaced)
        {
            var needed = old.DeclaredAccessibility == Accessibility.Private ? Accessibility.Protected : old.DeclaredAccessibility;
            fits = replaced.DeclaredAccessibility >= needed;
        }

        if (!fits || meaning != property.Name)
        {
            var accessors = property.SetMethod == null ? "{ get; }" : "{ get; set; } (the setter as accessible as now)";
            Block(place, $"'{property.Name}' is filled from the item. The new base class needs 'public {type} {property.Name} {accessors}' that gives the {meaning} of the item.");
            return;
        }

        var problem = ClassEditor.FindProblem(syntax);
        if (problem != null)
        {
            Block(place, $"'{property.Name}': {problem}");
            return;
        }

        removed.Add(syntax);
        Note(place, $"'{property.Name}' was removed. The base class has it.");
    }

    // The members of the replacement and its bases. Classes of models only count with code of their own.
    private IPropertySymbol? FindMember(INamedTypeSymbol? from, string name)
    {
        for (var type = from; type != null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            var isModel = _context.Code.Models.ContainsKey(type.OriginalDefinition);
            var found = type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(member => !member.IsStatic
                && (!isModel || member.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax syntax
                    && (_context.IsInRun((INamedTypeSymbol)type.OriginalDefinition) ? !ModelReader.IsItemProperty(member) : ModelReader.HasOwnCode(syntax))));
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private void CheckConstructors(ClassDeclarationSyntax part)
    {
        var properties = _type.GetMembers().OfType<IPropertySymbol>()
            .Where(property => property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax syntax
                && !ModelReader.HasOwnCode(syntax))
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var constructor in part.Members.OfType<ConstructorDeclarationSyntax>())
        {
            var set = constructor.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .Select(assignment => assignment.Left.ToString().Replace("this.", string.Empty, StringComparison.Ordinal))
                .FirstOrDefault(properties.Contains);
            if (set != null)
            {
                Block(constructor.Identifier.GetLocation(), $"A constructor sets '{set}'. That value would win over the field from then on.");
            }
        }
    }

    private void NoteSerializers(ClassDeclarationSyntax part)
    {
        foreach (var attribute in part.DescendantNodes().OfType<AttributeSyntax>())
        {
            var name = attribute.Name.ToString().Split('.')[^1];
            name = name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
            if (SerializerAttributes.Contains(name))
            {
                Note(attribute.GetLocation(), $"'[{name}]': the class now has members such as 'Axes', and a serializer would follow them.");
            }
        }
    }

    private static bool Is(AttributeData? attribute, string name) => attribute != null && KnownLibraries.Is(attribute.AttributeClass, GlassAttributes + name);

    private static IEnumerable<IPropertySymbol> Overridden(IPropertySymbol property)
    {
        for (var current = property; current != null; current = current.OverriddenProperty)
        {
            yield return current;
        }
    }

    private static IEnumerable<INamedTypeSymbol> BaseTypes(INamedTypeSymbol type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            yield return parent.OriginalDefinition;
        }
    }

    private void Block(Location place, string reason) => _plan.Reasons.Add(new ConversionNote(CodeScanner.ToCodeLocation(place), reason));

    private void Note(Location place, string text) => _plan.Notes.Add(new ConversionNote(CodeScanner.ToCodeLocation(place), text));
}
