using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>What the checks of the classes of one run share.</summary>
internal sealed class ConversionContext(ScannedCode code, MappingFile mapping, TemplateCatalog catalog)
{
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];

    public ScannedCode Code { get; } = code;

    public MappingFile Mapping { get; } = mapping;

    public TemplateCatalog Catalog { get; } = catalog;

    /// <summary>The classes that are converted together.</summary>
    public HashSet<INamedTypeSymbol> Run { get; } = new(SymbolEqualityComparer.Default);

    public bool IsInRun(INamedTypeSymbol type) => Run.Contains(type);

    /// <summary>The classes that this run writes for interfaces, by their names.</summary>
    public IReadOnlyDictionary<string, PlannedClass> Planned { get; init; } = new Dictionary<string, PlannedClass>();

    /// <summary>The map of a class. A new class has the maps of its interfaces.</summary>
    public GlassMap ReadMap(INamedTypeSymbol type)
    {
        if (!Planned.ContainsKey(type.ToDisplayString()))
        {
            return Code.Maps.Read(type);
        }

        var maps = type.AllInterfaces.OrderByDescending(parent => parent.AllInterfaces.Length).Select(Code.Maps.Read).ToList();
        var properties = new Dictionary<string, ScannedField?>(StringComparer.Ordinal);
        foreach (var (property, field) in maps.SelectMany(map => map.Properties))
        {
            properties.TryAdd(property, field);
        }

        return new GlassMap(null, properties) { OtherRules = maps.SelectMany(map => map.OtherRules).Distinct().ToList() };
    }

    /// <summary>The fields of the run with a type that is not known, by their IDs.</summary>
    public Dictionary<Guid, string> UnknownFields { get; } = [];

    /// <summary>The type to read a field as. A type that stays unknown is counted for the report.</summary>
    public string ReadFieldType(CatalogField field)
    {
        var type = Mapping.ReadFieldType(field.Type);
        if (!string.IsNullOrWhiteSpace(type) && !FieldTypes.IsKnown(type))
        {
            UnknownFields[field.Id] = type.Trim();
        }

        return type;
    }

    /// <summary>Whether a class is an Axlis class after the run.</summary>
    public bool IsConverted(INamedTypeSymbol type)
        => Run.Contains(type) || ModelReader.IsConverted(type);

    public INamedTypeSymbol? FindType(string name)
        => Code.Usage.DeclaredTypes.FirstOrDefault(type => type.ToDisplayString() == name);

    public SemanticModel ModelOf(SyntaxTree tree)
    {
        if (!_models.TryGetValue(tree, out var model))
        {
            _models[tree] = model = Code.Compilation.GetSemanticModel(tree);
        }

        return model;
    }
}

/// <summary>Finds the class for a type. It writes full names.</summary>
internal class PlainNames(ConversionContext context, INamedTypeSymbol owner) : ITypeNames
{
    public INamedTypeSymbol? FindClass(ITypeSymbol type, out string? problem)
    {
        problem = null;
        if (type.OriginalDefinition is not INamedTypeSymbol model || !context.Code.Models.ContainsKey(model))
        {
            return null;
        }

        var found = model.TypeKind == TypeKind.Interface ? FindImplementation(model, out problem) : model;
        if (found == null || !context.IsConverted(found))
        {
            return null;
        }

        var name = found.ToDisplayString();
        problem = found.IsAbstract || found.IsGenericType || !found.InstanceConstructors.Any(constructor => constructor is { Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public })
                ? $"'{name}' cannot be created: it needs a public constructor without parameters, and must not be abstract or generic."
                : null;
        return problem == null ? found : null;
    }

    private INamedTypeSymbol? FindImplementation(INamedTypeSymbol @interface, out string? problem)
    {
        var name = @interface.ToDisplayString();
        var classes = context.Code.Models.Keys
            .Where(type => type.TypeKind == TypeKind.Class && !type.IsAbstract
                && type.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default))
            .ToList();
        var own = InterfaceClasses.OwnClasses(@interface, classes).ToList();
        var chosen = context.Mapping.Implementations.FirstOrDefault(entry => entry.Interface == name)?.Class;
        var found = chosen != null ? classes.Find(type => type.ToDisplayString() == chosen)
            : context.Code.ClassOf.GetValueOrDefault(@interface) ?? (own.Count == 1 ? own[0] : null);
        // Without a choice, Glass Mapper goes on to choose the class, as it does for a base interface of all models.
        // A chosen class that is not there yet is written when the interface is converted.
        problem = found == null && chosen != null && own.Count > 0
            ? $"'implementations' names '{chosen}' for '{name}', but it is no class of the folder with this interface."
            : null;
        return found;
    }

    public virtual string Write(ITypeSymbol type) => type.ToDisplayString();

    public virtual string WriteFieldClass(string name) => name;

    public virtual string WriteBridge() => $"{FileNames.Bridge}.GlassBridge";

    protected INamedTypeSymbol Owner => owner;
}

/// <summary>Finds the class for a type, and writes names as one file understands them.</summary>
internal sealed class NamesInFile(ConversionContext context, INamedTypeSymbol owner, FileNames names, SemanticModel model, int position)
    : PlainNames(context, owner)
{
    public override string Write(ITypeSymbol type) => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToMinimalDisplayString(model, position);

    public override string WriteFieldClass(string name) => names.WriteFieldClass(name);

    public override string WriteBridge() => names.WriteBridge();
}

/// <summary>One run over some models.</summary>
internal sealed class Conversion(
    string folder, ScannedCode code, MappingFile mapping, TemplateCatalog catalog, InterfaceClasses interfaces)
{
    private readonly ConversionContext _context = new(code, mapping, catalog)
    {
        Planned = interfaces.Planned.ToDictionary(planned => planned.Class, StringComparer.Ordinal),
    };

    public ConversionResult Run(IReadOnlyList<string> names)
    {
        var results = new Dictionary<string, ModelConversion>(StringComparer.Ordinal);
        var open = new List<(INamedTypeSymbol Type, MappedModel Entry)>();
        // Converted classes that still ask Glass Mapper for values.
        var again = new List<INamedTypeSymbol>();
        foreach (var name in names)
        {
            if (interfaces.Open.TryGetValue(name, out var stopped))
            {
                results[name] = stopped;
                continue;
            }

            if (interfaces.Planned.FirstOrDefault(planned => planned.Interface == name) is { } planned)
            {
                var written = _context.FindType(planned.Class)!;
                open.Add((written, planned.Entry));
                _context.Run.Add(written);
                continue;
            }

            var (type, entry, state, reason) = Find(name);
            if (state == ConversionState.Skipped && type!.TypeKind == TypeKind.Class && ModelReader.IsConverted(type)
                && BridgeReads.Find(type).Any())
            {
                again.Add(type);
            }
            else if (state == null)
            {
                open.Add((type!, entry!));
                _context.Run.Add(type!);
            }
            else
            {
                var place = type == null ? new CodeLocation(string.Empty, 0) : CodeScanner.ToCodeLocation(type.Locations[0]);
                results[name] = new ModelConversion(name, state.Value, [new ConversionNote(place, reason!)], []);
            }
        }

        var files = ReadFiles(open.Select(model => model.Type).Concat(again));
        var plans = Settle(open, files, results);
        // The run is settled now, so it is known which classes are Axlis classes after it.
        var upgrades = new List<ClassPlan>();
        foreach (var type in again.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
        {
            var plan = BridgeReads.Check(_context, type);
            var name = type.ToDisplayString();
            if (plan.Edits.Count == 0)
            {
                results[name] = new ModelConversion(
                    name, ConversionState.Skipped, [new ConversionNote(CodeScanner.ToCodeLocation(type.Locations[0]), "It is already an Axlis class.")], plan.Notes);
            }
            else if (plan.Edits.Any(edit => !CanWrite(edit.Syntax.SyntaxTree, files)))
            {
                results[name] = new ModelConversion(
                    name, ConversionState.Blocked, [new ConversionNote(CodeScanner.ToCodeLocation(type.Locations[0]), Unwritable)], []);
            }
            else
            {
                upgrades.Add(plan);
            }
        }

        plans.AddRange(upgrades);
        var changed = Change(plans, files);
        var oldProperties = FindOldProperties();
        var bridgeProperties = FindBridgeProperties(plans);
        foreach (var plan in plans)
        {
            var name = plan.Type.ToDisplayString();
            if (_context.Planned.TryGetValue(name, out var planned))
            {
                // Properties have the interface as their type, and the report names the interface, which was asked for.
                results.Remove(name);
                results[planned.Interface] = new ModelConversion(
                    planned.Interface,
                    ConversionState.Converted,
                    [],
                    [
                        new ConversionNote(new CodeLocation(planned.File, 1), $"'{name}' is a new class for this interface."),
                        .. planned.Notes,
                        .. plan.Notes,
                        .. bridgeProperties[planned.Interface],
                    ]);
                continue;
            }

            // Properties can have the interface of the class as their type.
            var asked = _context.Code.ClassOf
                .Where(found => SymbolEqualityComparer.Default.Equals(found.Value, plan.Type))
                .SelectMany(found => bridgeProperties[found.Key.ToDisplayString()]);
            results[name] = new ModelConversion(
                name, ConversionState.Converted, [],
                [.. plan.Notes, .. FindOldUses(plan.Type, oldProperties[name].Concat(bridgeProperties[name]).Concat(asked))]);
        }

        // A blocked class is not written, and its reasons belong to the interface.
        foreach (var planned in _context.Planned.Values)
        {
            if (results.Remove(planned.Class, out var blocked))
            {
                results[planned.Interface] = blocked with { Model = planned.Interface };
            }
        }

        var unknown = _context.UnknownFields.Values
            .GroupBy(type => type, StringComparer.OrdinalIgnoreCase)
            .Select(group => new UnknownFieldType(group.Order(StringComparer.Ordinal).First(), group.Count()))
            .OrderBy(type => type.Type, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ConversionResult
        {
            Models = results.Values.OrderBy(result => result.Model, StringComparer.Ordinal).ToList(),
            Files = changed,
            UnknownFieldTypes = unknown,
        };
    }

    private (INamedTypeSymbol? Type, MappedModel? Entry, ConversionState? State, string? Reason) Find(string name)
    {
        var (type, library) = _context.Code.Models.FirstOrDefault(model => model.Key.ToDisplayString() == name);
        if (type == null)
        {
            return (null, null, ConversionState.Blocked, "The folder has no model with this name.");
        }

        var entry = _context.Mapping.Models.FirstOrDefault(model => model.Model == name);
        var itsClass = _context.Code.ClassOf.GetValueOrDefault(type)?.ToDisplayString();
        return type.TypeKind == TypeKind.Interface ? (type, null, ConversionState.Skipped,
                itsClass == null ? "An interface does not change." : $"An interface does not change. '{itsClass}' is its class, so convert that.")
            : _context.IsConverted(type) ? (type, null, ConversionState.Skipped, "It is already an Axlis class.")
            : _context.Mapping.BaseClasses.Any(replaced => replaced.From == name) ? (type, null, ConversionState.Skipped, "'baseClasses' names its replacement.")
            : entry?.State == MappingState.Skipped ? (type, null, ConversionState.Skipped, "A person skipped it.")
            // A class below a class that a person converted has both libraries, and its own part is still Glass Mapper.
            : library != ModelLibrary.Glass && !type.AllInterfaces.Any(parent => KnownLibraries.Is(parent, "Axlis.ORM.IExtendedItem"))
                ? (type, null, ConversionState.Blocked, $"Only Glass Mapper classes can be converted, and this one is {KnownLibraries.DisplayName(library)}.")
            : entry == null ? (type, null, ConversionState.Blocked, "It is not in the mapping file. Run 'axlis migrate map' again.")
            : entry.State is not (MappingState.Matched or MappingState.Confirmed)
                ? (type, null, ConversionState.Blocked, "No template is settled for it. Choose one with 'axlis migrate map confirm'.")
                : (type, entry, null, null);
    }

    private Dictionary<SyntaxTree, (System.Text.Encoding Encoding, string Text)?> ReadFiles(IEnumerable<INamedTypeSymbol> types)
        => types.SelectMany(type => type.DeclaringSyntaxReferences)
            .Select(reference => reference.SyntaxTree)
            .Distinct()
            .ToDictionary(
                tree => tree,
                tree => IsPlanned(tree)
                    ? (new System.Text.UTF8Encoding(true), tree.ToString())
                    : SourceFile.Read(Path.Combine(folder, tree.FilePath)));

    private bool IsPlanned(SyntaxTree tree) => _context.Planned.Values.Any(planned => planned.File == tree.FilePath);

    private const string Unwritable = "The file has a syntax error, or an encoding that cannot be written back.";

    private static bool CanWrite(SyntaxTree tree, Dictionary<SyntaxTree, (System.Text.Encoding Encoding, string Text)?> files)
        => files[tree] != null && !tree.GetDiagnostics().Any(found => found.Severity == DiagnosticSeverity.Error);

    // Converted classes outside the run that ask Glass Mapper for a class, by the name of that class.
    private ILookup<string, ConversionNote> FindBridgeProperties(List<ClassPlan> plans)
    {
        var run = plans.Select(plan => plan.Type).ToHashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        return _context.Code.Models.Keys
            .Where(model => model.TypeKind == TypeKind.Class && !run.Contains(model) && ModelReader.IsConverted(model))
            .SelectMany(model => BridgeReads.Find(model).Select(found => (model, found.Property)))
            .Select(use => (use.model, use.Property, Symbol: (IPropertySymbol)_context.ModelOf(use.Property.SyntaxTree).GetDeclaredSymbol(use.Property)!))
            .ToLookup(
                use => (ModelReader.GetElementType(use.Symbol.Type) ?? use.Symbol.Type).OriginalDefinition.ToDisplayString(),
                use => new ConversionNote(
                    CodeScanner.ToCodeLocation(use.Property.Identifier.GetLocation()),
                    $"'{use.model.ToDisplayString()}.{use.Symbol.Name}' asks Glass Mapper for this class. Convert '{use.model.ToDisplayString()}' again to replace the call."),
                StringComparer.Ordinal);
    }

    // A class that drops out can stop others that need it, so this goes on until nothing changes.
    private List<ClassPlan> Settle(
        List<(INamedTypeSymbol Type, MappedModel Entry)> open,
        Dictionary<SyntaxTree, (System.Text.Encoding Encoding, string Text)?> files,
        Dictionary<string, ModelConversion> results)
    {
        while (true)
        {
            var plans = open.Select(model => ClassCheck.Check(_context, model.Type, model.Entry)).ToList();
            foreach (var plan in plans)
            {
                plan.Reasons.AddRange(plan.Type.DeclaringSyntaxReferences
                    .Where(reference => !CanWrite(reference.SyntaxTree, files))
                    .Select(reference => new ConversionNote(
                        CodeScanner.ToCodeLocation(reference.SyntaxTree.GetLocation(reference.Span)), Unwritable)));
            }

            var blocked = plans.Where(plan => plan.Reasons.Count > 0).ToList();
            if (blocked.Count == 0)
            {
                return plans;
            }

            foreach (var plan in blocked)
            {
                var name = plan.Type.ToDisplayString();
                results[name] = new ModelConversion(name, ConversionState.Blocked, plan.Reasons.Distinct().ToList(), []);
                _context.Run.Remove(plan.Type);
                open.RemoveAll(model => SymbolEqualityComparer.Default.Equals(model.Type, plan.Type));
            }
        }
    }

    private List<ConvertedFile> Change(List<ClassPlan> plans, Dictionary<SyntaxTree, (System.Text.Encoding Encoding, string Text)?> files)
    {
        var changed = new List<ConvertedFile>();
        var edits = plans.SelectMany(plan => plan.Edits.Select(edit => (plan.Type, Edit: edit))).GroupBy(entry => entry.Edit.Syntax.SyntaxTree);
        foreach (var file in edits.OrderBy(group => group.Key.FilePath, StringComparer.Ordinal))
        {
            var tree = file.Key;
            var model = _context.ModelOf(tree);
            var root = (CompilationUnitSyntax)tree.GetRoot();
            var removed = file.SelectMany(entry => ClassEditor.GetOldAttributes(entry.Edit, model)).ToHashSet();
            var replaced = file.SelectMany(entry => entry.Edit.Properties)
                .Where(property => property.IsAgain)
                .Select(property => (SyntaxNode?)property.Syntax.AccessorList)
                .OfType<SyntaxNode>()
                .ToHashSet();
            var names = new FileNames(root, model, removed, replaced);
            var classes = file.Select(entry => Name(entry.Type, entry.Edit, names, model)).ToList();
            if (classes.Any(edit => edit.BaseClass == "ExtendedItem"))
            {
                var written = names.WriteExtendedItem();
                classes = classes.Select(edit => edit.BaseClass == "ExtendedItem" ? edit with { BaseClass = written } : edit).ToList();
            }

            var editor = new ClassEditor(root, model, names);
            var after = editor.Apply(classes);
            var (encoding, before) = files[tree]!.Value;
            var broken = CSharpSyntaxTree.ParseText(after, (CSharpParseOptions)tree.Options).GetDiagnostics()
                .FirstOrDefault(found => found.Severity == DiagnosticSeverity.Error);
            if (broken != null)
            {
                throw new InvalidOperationException($"The new text of '{tree.FilePath}' has a syntax error, so nothing is written. This is a bug: {broken}");
            }

            changed.Add(IsPlanned(tree)
                ? new ConvertedFile(tree.FilePath, string.Empty, after, encoding, [(0, 0, after)]) { IsNew = true }
                : new ConvertedFile(tree.FilePath, before, after, encoding, editor.Changes));
        }

        return changed;
    }

    // Writes the code of the properties again, with the names that this file understands.
    private ClassEdit Name(INamedTypeSymbol type, ClassEdit edit, FileNames names, SemanticModel model)
        => edit with
        {
            Properties = edit.Properties
                .Select(property => property with
                {
                    Reader = FieldReader.Create(
                        model.GetDeclaredSymbol(property.Syntax)!.Type,
                        property.Field,
                        property.ReadsStoredText,
                        new NamesInFile(_context, type, names, model, property.Syntax.SpanStart),
                        property.Syntax.Type.ToString(),
                        _context.ReadFieldType(property.Field)),
                })
                .ToList(),
        };

    // The properties of classes that stay with Glass Mapper, by the name of their type. One pass over all models,
    // because a search for each converted class grows with the square of the models.
    private ILookup<string, ConversionNote> FindOldProperties()
    {
        var run = _context.Run.Select(converted => converted.ToDisplayString()).ToHashSet(StringComparer.Ordinal);
        return _context.Code.Report.Models
            .Where(model => !model.IsConverted && !run.Contains(model.Name))
            .SelectMany(model => model.References.Select(reference => (model, reference)))
            .ToLookup(
                use => use.reference.Type,
                use => new ConversionNote(
                    use.model.Location,
                    $"'{use.model.Name}.{use.reference.Property}' has this class as its type, and Glass Mapper still fills '{use.model.Name}'."),
                StringComparer.Ordinal);
    }

    // Code that still asks Glass Mapper for the class, and old classes with a property of its type.
    private IEnumerable<ConversionNote> FindOldUses(INamedTypeSymbol type, IEnumerable<ConversionNote> properties)
    {
        var calls = _context.Code.Usage.TypeArguments
            .Where(use => KnownLibraries.LibraryOf(use.Parameter) == ModelLibrary.Glass
                && SymbolEqualityComparer.Default.Equals((ModelReader.GetElementType(use.Argument) ?? use.Argument).OriginalDefinition, type))
            .Select(use => new ConversionNote(
                CodeScanner.ToCodeLocation(use.Location),
                KnownLibraries.Is(use.Parameter.DeclaringType, "Glass.Mapper.Sc.Maps.SitecoreGlassMap")
                    ? $"Delete the map class of '{type.Name}'. Glass Mapper does not fill a converted class through it."
                    : $"Code asks Glass Mapper for '{type.Name}'. This works only with the bridge."));
        return calls.Concat(properties).Distinct();
    }
}
