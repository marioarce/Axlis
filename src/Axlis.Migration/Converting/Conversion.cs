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
            problem = $"Properties of the type '{type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}' cannot be converted yet.";
            return null;
        }

        var found = model.TypeKind == TypeKind.Interface ? FindImplementation(model, out problem) : model;
        if (found == null)
        {
            return null;
        }

        var name = found.ToDisplayString();
        problem = !context.IsConverted(found) ? $"'{name}' is not converted and not in this run."
            : found.IsAbstract || found.IsGenericType || !found.InstanceConstructors.Any(constructor => constructor is { Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public })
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
            .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal)
            .ToList();
        var chosen = context.Mapping.Implementations.FirstOrDefault(entry => entry.Interface == name)?.Class;
        var found = chosen != null ? classes.Find(type => type.ToDisplayString() == chosen) : classes.Count == 1 ? classes[0] : null;
        problem = found != null ? null
            : chosen != null ? $"'implementations' names '{chosen}' for '{name}', but it is no class of the folder with this interface."
            : classes.Count == 0 ? $"'{name}' has no class. It needs one."
            : $"'{name}' has {classes.Count} classes: {string.Join(", ", classes.Select(type => type.ToDisplayString()))}. Name one in 'implementations' of the mapping file.";
        return found;
    }

    public virtual string Write(ITypeSymbol type) => type.ToDisplayString();

    public virtual string WriteFieldClass(string name) => name;

    protected INamedTypeSymbol Owner => owner;
}

/// <summary>Finds the class for a type, and writes names as one file understands them.</summary>
internal sealed class NamesInFile(ConversionContext context, INamedTypeSymbol owner, FileNames names, SemanticModel model, int position)
    : PlainNames(context, owner)
{
    public override string Write(ITypeSymbol type) => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToMinimalDisplayString(model, position);

    public override string WriteFieldClass(string name) => names.WriteFieldClass(name);
}

/// <summary>One run over some models.</summary>
internal sealed class Conversion(string folder, ScannedCode code, MappingFile mapping, TemplateCatalog catalog)
{
    private readonly ConversionContext _context = new(code, mapping, catalog);

    public ConversionResult Run(IReadOnlyList<string> names)
    {
        var results = new Dictionary<string, ModelConversion>(StringComparer.Ordinal);
        var open = new List<(INamedTypeSymbol Type, MappedModel Entry)>();
        foreach (var name in names)
        {
            var (type, entry, state, reason) = Find(name);
            if (state == null)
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

        var files = ReadFiles(open.Select(model => model.Type));
        var plans = Settle(open, files, results);
        var changed = Change(plans, files);
        var oldProperties = FindOldProperties();
        foreach (var plan in plans)
        {
            var name = plan.Type.ToDisplayString();
            results[name] = new ModelConversion(name, ConversionState.Converted, [], [.. plan.Notes, .. FindOldUses(plan.Type, oldProperties[name])]);
        }

        return new ConversionResult { Models = results.Values.OrderBy(result => result.Model, StringComparer.Ordinal).ToList(), Files = changed };
    }

    private (INamedTypeSymbol? Type, MappedModel? Entry, ConversionState? State, string? Reason) Find(string name)
    {
        var (type, library) = _context.Code.Models.FirstOrDefault(model => model.Key.ToDisplayString() == name);
        if (type == null)
        {
            return (null, null, ConversionState.Blocked, "The folder has no model with this name.");
        }

        var entry = _context.Mapping.Models.FirstOrDefault(model => model.Model == name);
        return type.TypeKind == TypeKind.Interface ? (type, null, ConversionState.Skipped, "An interface does not change.")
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
            .ToDictionary(tree => tree, tree => SourceFile.Read(Path.Combine(folder, tree.FilePath)));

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
                    .Where(reference => files[reference.SyntaxTree] == null
                        || reference.SyntaxTree.GetDiagnostics().Any(found => found.Severity == DiagnosticSeverity.Error))
                    .Select(reference => new ConversionNote(
                        CodeScanner.ToCodeLocation(reference.SyntaxTree.GetLocation(reference.Span)),
                        "The file has a syntax error, or an encoding that cannot be written back.")));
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
            var names = new FileNames(root, model, removed);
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

            changed.Add(new ConvertedFile(tree.FilePath, before, after, encoding, editor.Changes));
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
                        new NamesInFile(_context, type, names, model, property.Syntax.SpanStart)),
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
