using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Checking;

/// <summary>
/// Compares the <c>Axlis.ORM</c> classes of a folder with the template catalog. It finds what a compiler cannot see,
/// such as a property that stays empty. It reads only, and does not build the project.
/// </summary>
public static class ModelChecker
{
    /// <summary>Checks all Axlis classes of a folder, also those that were written by hand.</summary>
    /// <param name="folder">The folder with the code.</param>
    /// <param name="mapping">The mapping file.</param>
    /// <param name="catalog">The templates.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static CheckResult Check(string folder, MappingFile mapping, TemplateCatalog catalog, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(catalog);

        var confirmed = mapping.Models.Where(entry => entry.State == MappingState.Confirmed).Select(entry => entry.Model);
        var code = CodeScanner.Read(folder, confirmed, cancellationToken);
        return new Checker(code, mapping, catalog).Run(cancellationToken);
    }

    // The field classes that only fit some field types. A TextField reads the stored text of every field.
    private static readonly Dictionary<string, string[]> OtherTypes = new(StringComparer.Ordinal)
    {
        ["ImageField"] = ["Image"],
        ["FileField"] = ["File"],
        ["HyperlinkField"] = ["General Link", "General Link with Search", "link"],
        ["DateField"] = ["Date", "Datetime"],
    };

    private sealed class Checker(ScannedCode code, MappingFile mapping, TemplateCatalog catalog)
    {
        private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];
        private readonly List<CheckFinding> _findings = [];

        public CheckResult Run(CancellationToken cancellationToken)
        {
            var classes = code.Usage.DeclaredTypes
                .Where(type => type.TypeKind == TypeKind.Class && ModelReader.IsConverted(type))
                .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
                .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal)
                .ToList();
            var templates = classes.ToDictionary(type => type, GetTemplateId, (IEqualityComparer<INamedTypeSymbol>)SymbolEqualityComparer.Default);
            var covered = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            foreach (var type in classes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (templates[type] is { } id && FindTemplate(type, id) is { } template)
                {
                    CheckClass(type, template);
                    covered.UnionWith(Chain(type));
                }
            }

            // A base class is checked with the classes that derive from it. Without any, nothing was compared.
            foreach (var type in classes.Where(type => templates[type] == null && !covered.Contains(type)))
            {
                if (GetMembers(type, inherited: false).Any(member => FieldCalls(member).Any()))
                {
                    Add(CheckLevel.Information, type, type.Locations[0], "It has no template, so its fields were not checked.");
                }
            }

            CheckSharedTemplates(templates);
            CheckOldUses(classes);
            return new CheckResult
            {
                Classes = classes.Count,
                Findings = _findings
                    .Distinct()
                    .OrderBy(finding => finding.Level)
                    .ThenBy(finding => finding.Location.File, StringComparer.Ordinal)
                    .ThenBy(finding => finding.Location.Line)
                    .ThenBy(finding => finding.Text, StringComparer.Ordinal)
                    .ToList(),
            };
        }

        private string? GetTemplateId(INamedTypeSymbol type)
        {
            if (type.GetAttributes().Any(attribute => KnownLibraries.Is(attribute.AttributeClass, "Axlis.ORM.Attributes.SitecoreTemplateAttribute")))
            {
                return code.Attributes.GetTemplateId(type) ?? string.Empty;
            }

            var name = type.ToDisplayString();
            return mapping.Models.FirstOrDefault(entry => entry.Model == name && entry.State != MappingState.Skipped)?.TemplateId?.ToString();
        }

        private CatalogTemplate? FindTemplate(INamedTypeSymbol type, string id)
        {
            if (Guid.TryParse(id, out var parsed) && catalog.FindTemplate(parsed) is { } found)
            {
                return found;
            }

            Add(CheckLevel.Error, type, type.Locations[0], id.Length == 0
                ? "The template ID in '[SitecoreTemplate]' cannot be read."
                : $"The catalog has no template with the ID '{id}'.");
            return null;
        }

        private void CheckClass(INamedTypeSymbol type, CatalogTemplate template)
        {
            var fields = catalog.GetAllFields(template.Id);
            var incomplete = catalog.GetMissingBaseTemplateIds(template.Id).Count > 0
                ? " The catalog lacks base templates, so export it again first."
                : string.Empty;
            foreach (var member in GetMembers(type, inherited: true))
            {
                var property = member as IPropertySymbol;
                var attribute = property?.GetAttributes().FirstOrDefault(
                    found => KnownLibraries.Is(found.AttributeClass, "Axlis.ORM.Attributes.SitecoreFieldAttribute"));
                var (name, id) = attribute == null ? (null, null) : code.Attributes.GetField(attribute);
                var calls = FieldCalls(member).ToList();
                if (property != null && IsAuto(property))
                {
                    if (attribute != null)
                    {
                        Add(CheckLevel.Error, type, property.Locations[0], $"'{property.Name}' has '[SitecoreField]' and no code. Nothing fills it.");
                    }
                    else if (Find(fields, property.Name) != null)
                    {
                        Add(CheckLevel.Error, type, property.Locations[0],
                            $"The template has a field '{property.Name}', but '{property.Name}' has no code. Nothing fills it.");
                    }
                }

                CatalogField? declared = null;
                if (attribute != null)
                {
                    var wanted = name ?? property!.Name;
                    var byId = Guid.TryParse(id, out var parsed) ? fields.FirstOrDefault(field => field.Id == parsed) : null;
                    declared = byId ?? Find(fields, wanted);
                    if (declared == null)
                    {
                        Add(CheckLevel.Error, type, property!.Locations[0], $"The template has no field '{wanted}'{(id == null ? string.Empty : $" or '{id}'")}.{incomplete}");
                    }
                    else if (byId != null && !byId.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        Add(CheckLevel.Error, type, property!.Locations[0],
                            $"The field '{wanted}' is now called '{byId.Name}'. Fields are read by name, so '{property.Name}' is empty.");
                    }
                }

                foreach (var (fieldName, fieldClass, place) in calls)
                {
                    var same = name != null && fieldName.Equals(name, StringComparison.OrdinalIgnoreCase);
                    if (name != null && !same)
                    {
                        Add(CheckLevel.Error, type, place, $"'{property!.Name}' names the field '{name}' in '[SitecoreField]' and '{fieldName}' in 'GetField'.");
                    }

                    var field = same ? declared : Find(fields, fieldName);
                    if (field == null)
                    {
                        if (!same)
                        {
                            Add(CheckLevel.Error, type, place, $"The template has no field '{fieldName}'.{incomplete}");
                        }
                    }
                    else if (fieldClass != null && !Fits(fieldClass, field.Type))
                    {
                        Add(CheckLevel.Error, type, place, $"'{fieldClass}' does not fit the field '{field.Name}' of the type '{field.Type}'.");
                    }
                }
            }
        }

        private static CatalogField? Find(IReadOnlyList<CatalogField> fields, string name)
            => fields.FirstOrDefault(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        // Only a mismatch that is certain is an error. A custom field type can hold anything.
        private static bool Fits(string fieldClass, string type)
        {
            var kind = FieldTypes.GetKind(type);
            var isKnown = kind is not (FieldKind.Unknown or FieldKind.Other)
                || OtherTypes.Values.Any(types => types.Contains(type, StringComparer.OrdinalIgnoreCase));
            if (!isKnown)
            {
                return true;
            }

            return fieldClass switch
            {
                "BooleanField" => kind == FieldKind.Checkbox,
                "IntegerField" or "NumberField" => kind is FieldKind.Number or FieldKind.Text,
                "NameValueListField" => kind == FieldKind.NameValueList,
                "ItemReferenceField" => kind == FieldKind.Reference,
                "MultilistField" => kind == FieldKind.ReferenceList,
                _ => !OtherTypes.TryGetValue(fieldClass, out var types) || types.Contains(type, StringComparer.OrdinalIgnoreCase),
            };
        }

        // The class itself and the classes of the folder below it.
        private IEnumerable<INamedTypeSymbol> Chain(INamedTypeSymbol type)
        {
            for (var current = type; current != null && current.DeclaringSyntaxReferences.Length > 0; current = current.BaseType)
            {
                yield return current.OriginalDefinition;
            }
        }

        // The members that have code of the project. A member replaces the one of the same name further down.
        private IEnumerable<ISymbol> GetMembers(INamedTypeSymbol type, bool inherited)
            => (inherited ? Chain(type) : [type])
                .SelectMany(owner => owner.GetMembers())
                .Where(member => !member.IsImplicitlyDeclared && !member.IsStatic
                    && member is IPropertySymbol { IsIndexer: false } or IMethodSymbol { MethodKind: MethodKind.Ordinary })
                .DistinctBy(member => member is IPropertySymbol ? member.Name : member.ToDisplayString());

        private static bool IsAuto(IPropertySymbol property)
            => property is { IsAbstract: false, ExplicitInterfaceImplementations.Length: 0 }
                && property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax { ExpressionBody: null, AccessorList: { } accessors }
                && accessors.Accessors.All(accessor => accessor.Body == null && accessor.ExpressionBody == null);

        // Calls of GetField on the item itself, with a name that is known without running the code.
        private IEnumerable<(string Name, string? FieldClass, Location Place)> FieldCalls(ISymbol member)
        {
            foreach (var reference in member.DeclaringSyntaxReferences)
            {
                foreach (var call in reference.GetSyntax().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    var method = call.Expression is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } access
                        ? access.Name
                        : call.Expression as SimpleNameSyntax;
                    if (method?.Identifier.ValueText != "GetField" || call.ArgumentList.Arguments is not [var argument]
                        || ModelOf(call.SyntaxTree).GetConstantValue(argument.Expression) is not { HasValue: true, Value: string name })
                    {
                        continue;
                    }

                    var type = method is GenericNameSyntax { TypeArgumentList.Arguments: [var written] }
                        ? written.ToString().Split('.', ':')[^1]
                        : null;
                    yield return (name, type, call.GetLocation());
                }
            }
        }

        private void CheckSharedTemplates(Dictionary<INamedTypeSymbol, string?> templates)
        {
            var shared = templates
                .Where(entry => Guid.TryParse(entry.Value, out _))
                .GroupBy(entry => Guid.Parse(entry.Value!), entry => entry.Key)
                .Where(group => group.Count() > 1);
            foreach (var group in shared)
            {
                var types = group.OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal).ToList();
                Add(CheckLevel.Information, types[0], types[0].Locations[0],
                    $"These classes have the same template: {string.Join(", ", types.Select(type => type.ToDisplayString()))}.");
            }
        }

        // What still needs the bridge between the old library and Axlis.
        private void CheckOldUses(List<INamedTypeSymbol> classes)
        {
            var converted = classes.ToDictionary(type => type.ToDisplayString(), StringComparer.Ordinal);
            foreach (var use in code.Usage.TypeArguments)
            {
                var argument = (ModelReader.GetElementType(use.Argument) ?? use.Argument).OriginalDefinition.ToDisplayString();
                if (KnownLibraries.LibraryOf(use.Parameter) is ModelLibrary.Glass or ModelLibrary.Synthesis && converted.TryGetValue(argument, out var type))
                {
                    Add(CheckLevel.Warning, type, use.Location,
                        KnownLibraries.Is(use.Parameter.DeclaringType, "Glass.Mapper.Sc.Maps.SitecoreGlassMap")
                            ? $"Delete the map class of '{type.Name}'. Glass Mapper does not fill a converted class through it."
                            : $"Code asks the old library for '{type.Name}'. This works only with the bridge.");
                }
            }

            foreach (var model in code.Report.Models.Where(model => !model.IsConverted))
            {
                foreach (var reference in model.References.Where(reference => converted.ContainsKey(reference.Type)))
                {
                    _findings.Add(new CheckFinding(CheckLevel.Warning, model.Name, model.Location,
                        $"'{model.Name}.{reference.Property}' has the converted class '{reference.Type}' as its type, and the old library fills '{model.Name}'."));
                }
            }
        }

        private SemanticModel ModelOf(SyntaxTree tree)
        {
            if (!_models.TryGetValue(tree, out var model))
            {
                _models[tree] = model = code.Compilation.GetSemanticModel(tree);
            }

            return model;
        }

        private void Add(CheckLevel level, INamedTypeSymbol type, Location place, string text)
            => _findings.Add(new CheckFinding(level, type.ToDisplayString(), CodeScanner.ToCodeLocation(place), text));
    }
}
