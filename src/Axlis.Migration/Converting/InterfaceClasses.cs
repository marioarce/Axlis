using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>A class to write for an interface that has none, still as a Glass Mapper class.</summary>
/// <param name="Interface">The name of the interface.</param>
/// <param name="Class">The name of the class with its namespace.</param>
/// <param name="File">The path of the new file, from the scanned folder.</param>
/// <param name="Text">The text, which is then converted like any other class.</param>
/// <param name="Entry">The mapping entry of the interface, for the class.</param>
/// <param name="Notes">What a person has to do after the file is written.</param>
internal sealed record PlannedClass(
    string Interface, string Class, string File, string Text, MappedModel Entry, IReadOnlyList<ConversionNote> Notes);

/// <summary>
/// Plans a class for each interface that has a template and no class. Glass Mapper makes an object for such an
/// interface while the site runs, and Axlis.ORM needs a class. The class is written as a Glass Mapper class with the
/// properties of the interface, so that the usual rules convert it.
/// </summary>
internal sealed class InterfaceClasses(string folder, ScannedCode code, MappingFile mapping)
{
    // Glass Mapper has types with these names, so a class with one of them would make them ambiguous.
    private static readonly string[] GlassNames = ["File", "Image", "Link"];

    private readonly List<PlannedClass> _planned = [];

    public IReadOnlyList<PlannedClass> Planned => _planned;

    /// <summary>The interfaces of the names that get no class, with the reason.</summary>
    public Dictionary<string, ModelConversion> Open { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The classes of the folder that belong to an interface: those that have it, and no other interface that derives
    /// from it. A class of a derived interface is not a class of its base interfaces.
    /// </summary>
    public static IEnumerable<INamedTypeSymbol> OwnClasses(INamedTypeSymbol @interface, IEnumerable<INamedTypeSymbol> types)
        => types.Where(type => type.TypeKind == TypeKind.Class && !type.IsAbstract
            && type.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default)
            && !type.AllInterfaces.Any(other => !SymbolEqualityComparer.Default.Equals(other, @interface)
                && other.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default)));

    public void Plan(IEnumerable<string> names)
    {
        var interfaces = code.Models.Keys
            .Where(type => type.TypeKind == TypeKind.Interface && code.Models[type] == ModelLibrary.Glass)
            .ToDictionary(type => type.ToDisplayString(), StringComparer.Ordinal);
        foreach (var name in names)
        {
            var entry = mapping.Models.FirstOrDefault(model => model.Model == name);
            if (interfaces.TryGetValue(name, out var type) && entry is { State: MappingState.Matched or MappingState.Confirmed })
            {
                Plan(type, entry);
            }
        }
    }

    private void Plan(INamedTypeSymbol type, MappedModel entry)
    {
        var name = type.ToDisplayString();
        var chosen = mapping.Implementations.FirstOrDefault(choice => choice.Interface == name)?.Class;
        var classes = code.Models.Keys.Where(model => model.TypeKind == TypeKind.Class).ToList();
        var named = chosen == null ? null : FindType(chosen);
        if (OwnClasses(type, classes).Any() || (chosen == null && code.ClassOf.ContainsKey(type))
            || (named != null && !CannotBeCreated(named, type)))
        {
            return;
        }

        var place = CodeScanner.ToCodeLocation(type.Locations[0]);
        if (chosen == null && code.SeveralClasses.TryGetValue(type, out var several))
        {
            Stop(ConversionState.Skipped, $"Several classes implement it: {string.Join(", ", several.Select(found => found.ToDisplayString()))}. Name one in 'implementations' of the mapping file.");
            return;
        }

        var others = classes.Where(model => model.AllInterfaces.Contains(type, SymbolEqualityComparer.Default)).ToList();
        if (chosen == null && others.Count > 0)
        {
            Stop(ConversionState.Skipped, "Classes of interfaces below it implement it, so a person has to decide. To give it a class of its own, name one in 'implementations' of the mapping file.");
            return;
        }

        var reasons = new List<string>();
        var source = (InterfaceDeclarationSyntax)ModelReader.GetDeclarations(type).First();
        var space = type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString();
        string simple;
        if (chosen != null)
        {
            var dot = chosen.LastIndexOf('.');
            (space, simple) = (dot < 0 ? string.Empty : chosen[..dot], chosen[(dot + 1)..]);
        }
        else
        {
            simple = type.Name.Length > 1 && type.Name[0] == 'I' && char.IsUpper(type.Name[1]) ? type.Name[1..] : type.Name;
        }

        var full = space.Length == 0 ? simple : $"{space}.{simple}";
        var home = type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString();
        var path = FindPath(space, simple, source.SyntaxTree.FilePath, isNextToInterface: space == home);
        if (type.IsGenericType || type.ContainingType != null)
        {
            reasons.Add("It is generic or inside another type, and no class can be written for it.");
        }

        if (!SyntaxFacts.IsValidIdentifier(simple) || SyntaxFacts.GetKeywordKind(simple) != SyntaxKind.None
            || (space.Length > 0 && !space.Split('.').All(SyntaxFacts.IsValidIdentifier)))
        {
            reasons.Add($"'{full}' is no name for a class.");
        }
        else if (chosen == null && GlassNames.Contains(simple))
        {
            reasons.Add($"Glass Mapper has a type '{simple}', and a class with this name would clash with it. Name the class in 'implementations' of the mapping file.");
        }
        else if (FindType(full) is { } there && CannotBeCreated(there, type))
        {
            reasons.Add($"'{full}' implements this interface, but Axlis cannot create it: it needs a public constructor without parameters, and must not be abstract or generic. Change it, or name another class in 'implementations' of the mapping file.");
        }
        else if (FindType(full) != null || _planned.Any(planned => planned.Class == full))
        {
            reasons.Add($"The name '{full}' is taken. Name another class in 'implementations' of the mapping file.");
        }
        else if (Exists(path) || _planned.Any(planned => planned.File.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add($"The file '{path}' is there already. Name another class in 'implementations' of the mapping file.");
        }

        var chain = type.AllInterfaces.Prepend(type).ToList();
        var foreign = chain.Where(parent => parent.TypeKind == TypeKind.Error).Select(parent => parent.Name).ToList();
        if (foreign.Count > 0)
        {
            reasons.Add($"The folder does not have {string.Join(", ", foreign.Select(parent => $"'{parent}'"))}.");
        }

        var baseClass = FindBaseClass(type, classes, reasons);
        var members = FindMembers(chain, baseClass, reasons);
        if (reasons.Count > 0)
        {
            Stop(ConversionState.Blocked, [.. reasons]);
            return;
        }

        var text = Write(space, simple, source, chain, baseClass, members, reasons);
        if (text == null)
        {
            Stop(ConversionState.Blocked, [.. reasons]);
            return;
        }

        var notes = FindProjectFile(path) is { } project
            ? new[] { new ConversionNote(new CodeLocation(path, 1), $"'{project}' lists its files one by one. Add '{path}' to it.") }
            : [];
        _planned.Add(new PlannedClass(name, full, path, text, entry, notes));

        void Stop(ConversionState state, params string[] texts)
            => Open[name] = new ModelConversion(name, state, texts.Select(text => new ConversionNote(place, text)).ToList(), []);
    }

    // A class with the interface that the scan did not take as its class.
    private bool CannotBeCreated(INamedTypeSymbol found, INamedTypeSymbol @interface)
        => found.TypeKind == TypeKind.Class && !code.Models.ContainsKey(found)
            && found.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default);

    private INamedTypeSymbol? FindType(string name)
        => code.Usage.DeclaredTypes.FirstOrDefault(type => type.ToDisplayString() == name);

    // The class of 'baseClasses' that implements the most derived interface below this one.
    private INamedTypeSymbol? FindBaseClass(INamedTypeSymbol type, List<INamedTypeSymbol> classes, List<string> reasons)
    {
        var found = mapping.BaseClasses
            .Select(entry => FindType(entry.To))
            .OfType<INamedTypeSymbol>()
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Select(model => (Class: model, Shared: type.AllInterfaces.Where(model.AllInterfaces.Contains).ToList()))
            .Where(candidate => candidate.Shared.Count > 0)
            .ToList();

        // One class is more derived than another when it has all of its interfaces, and more.
        var best = found
            .Where(candidate => !found.Any(other => other.Shared.Count > candidate.Shared.Count
                && candidate.Shared.All(shared => other.Shared.Contains(shared, SymbolEqualityComparer.Default))))
            .ToList();
        if (best.Count <= 1)
        {
            return best.FirstOrDefault().Class;
        }

        reasons.Add($"It is not clear which base class it gets: {string.Join(", ", best.Select(candidate => candidate.Class.ToDisplayString()))}.");
        return null;
    }

    // The properties of the interface and of its bases that the base class does not have.
    private static List<(IPropertySymbol Property, bool CanSet)> FindMembers(
        List<INamedTypeSymbol> chain, INamedTypeSymbol? baseClass, List<string> reasons)
    {
        var members = new List<(IPropertySymbol Property, bool CanSet)>();
        foreach (var member in chain.Where(parent => KnownLibraries.LibraryOf(parent) == null).SelectMany(parent => parent.GetMembers()))
        {
            if (member is IMethodSymbol { AssociatedSymbol: not null })
            {
                continue;
            }

            if (member is not IPropertySymbol { IsStatic: false, IsIndexer: false } property)
            {
                reasons.Add($"It has '{member.Name}', which is no property. Write the class by hand.");
                continue;
            }

            var inBase = FindInBase(baseClass, property.Name);
            if (inBase != null)
            {
                if (!SameType(inBase.Type, property.Type) || (property.SetMethod != null && inBase.SetMethod == null))
                {
                    reasons.Add($"The base class has '{property.Name}' with another type or without a setter.");
                }

                continue;
            }

            var index = members.FindIndex(other => other.Property.Name == property.Name);
            if (index < 0)
            {
                members.Add((property, property.SetMethod != null));
            }
            else if (!SameType(members[index].Property.Type, property.Type))
            {
                reasons.Add($"Two interfaces have '{property.Name}' with other types. Write the class by hand.");
            }
            else if (property.SetMethod != null)
            {
                members[index] = (members[index].Property, true);
            }
        }

        return members;
    }

    private static bool SameType(ITypeSymbol first, ITypeSymbol second)
        => first.ToDisplayString(NullableFlowState.None) == second.ToDisplayString(NullableFlowState.None);

    private static IPropertySymbol? FindInBase(INamedTypeSymbol? from, string name)
    {
        for (var type = from; type != null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(member =>
                !member.IsStatic && member.DeclaredAccessibility == Accessibility.Public) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // Names that start with one of these are full names, also when their assembly is not there.
    private static readonly string[] Roots = ["global::", "System.", "Microsoft.", "Sitecore.", "Glass."];

    private static readonly SymbolDisplayFormat GlobalNames = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // The text of the new file. A type is written as the interface writes it where that means the same type in the
    // new file, and with its full name where it does not. A type that the folder does not have has no full name to
    // write, so it can give a reason why there is no class.
    private string? Write(
        string space,
        string name,
        InterfaceDeclarationSyntax source,
        List<INamedTypeSymbol> chain,
        INamedTypeSymbol? baseClass,
        List<(IPropertySymbol Property, bool CanSet)> members,
        List<string> reasons)
    {
        var newLine = source.SyntaxTree.ToString().Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var declarations = chain.SelectMany(ModelReader.GetDeclarations).ToList();
        var bases = new[] { baseClass, chain[0] }.OfType<INamedTypeSymbol>().ToList();
        var written = members
            .Select(member => ((PropertyDeclarationSyntax)member.Property.DeclaringSyntaxReferences[0].GetSyntax()).Type.ToString())
            .ToList();

        // The types of the properties are written as the interfaces write them, so they need the same imports.
        var directives = declarations
            .SelectMany(declaration => declaration.SyntaxTree.GetRoot().DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<UsingDirectiveSyntax>())
            .Select(directive => (Alias: directive.Alias?.Name.Identifier.ValueText, Text: WriteUsing(directive)))
            .Distinct()
            .ToList();

        // Two files can give one alias to two types. Neither can stay, and full names take their place.
        var twice = directives.Where(directive => directive.Alias != null).GroupBy(directive => directive.Alias)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key!)
            .ToList();

        var unknown = members.Select((member, index) => (member.Property.Type, Text: written[index]))
            .Where(member => IsUnknown(member.Type))
            .ToList();
        foreach (var (type, text) in unknown)
        {
            var names = SyntaxFactory.ParseTypeName(text).DescendantNodesAndSelf().ToList();
            if (names.OfType<IdentifierNameSyntax>().Any(found => twice.Contains(found.Identifier.ValueText)))
            {
                reasons.Add($"The files of the interfaces use '{text}' for different types. Write the class by hand.");
            }
            else if (space != chain[0].ContainingNamespace.ToDisplayString()
                && names.OfType<QualifiedNameSyntax>().Any(found => !Roots.Any(root => found.ToString().StartsWith(root, StringComparison.Ordinal))))
            {
                reasons.Add($"The folder does not have '{text}', so its full name is not known, and another namespace may not find it. Name a class in the namespace of the interface, or write the class by hand.");
            }
        }

        if (reasons.Count > 0)
        {
            return null;
        }

        var usings = directives.Where(directive => directive.Alias == null || !twice.Contains(directive.Alias))
            .Select(directive => directive.Text)
            .Concat(chain.Concat(bases)
                .Select(type => type.ContainingNamespace)
                // A type that is not known may be in a namespace around that of its interface.
                .SelectMany(found => unknown.Count > 0 ? Around(found) : [found])
                .Where(found => !found.IsGlobalNamespace
                    && !($"{space}.").StartsWith(found.ToDisplayString() + ".", StringComparison.Ordinal))
                .Select(found => $"using {found.ToDisplayString()};"))
            .Append("using Glass.Mapper.Sc.Configuration.Attributes;")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var declarationOfType = source.AttributeLists.SelectMany(list => list.Attributes)
            .Where(attribute => attribute.Name.ToString().Split('.')[^1] is "SitecoreType" or "SitecoreTypeAttribute")
            .Select(attribute => attribute.ArgumentList?.ToString())
            .FirstOrDefault();
        var isNullable = declarations.Any(found => found.SyntaxTree.ToString().Contains("#nullable enable", StringComparison.Ordinal));
        var symbols = bases.Cast<ITypeSymbol>().Concat(members.Select(member => member.Property.Type)).ToList();
        var types = bases.Select(type => type.Name).Concat(written).ToList();

        // First as written, then with the full name, and with 'global::' if a namespace nearby hides even that.
        for (var attempt = 0; ; attempt++)
        {
            var text = Compose(types);
            var wrong = FindWrongTypes(text, source, symbols);
            if (wrong.Count == 0 || attempt == 2)
            {
                return text;
            }

            foreach (var index in wrong)
            {
                types[index] = attempt == 0 ? symbols[index].ToDisplayString() : symbols[index].ToDisplayString(GlobalNames);
            }
        }

        string Compose(List<string> names)
        {
            var declaration = new List<string>
            {
                $"[SitecoreType{declarationOfType}]",
                $"public class {name} : {string.Join(", ", names.Take(bases.Count))}",
                "{",
            };
            declaration.AddRange(members.SelectMany((member, index) =>
            {
                var line = $"    public virtual {names[bases.Count + index]} {member.Property.Name} {{ get; {(member.CanSet ? "set; " : "")}}}";
                return index == 0 ? new[] { line } : ["", line];
            }));
            declaration.Add("}");

            var lines = new List<string>();
            if (isNullable)
            {
                lines.AddRange(["#nullable enable", ""]);
            }

            lines.AddRange(usings);
            lines.Add("");
            if (space.Length == 0)
            {
                lines.AddRange(declaration);
            }
            else if (source.Parent is FileScopedNamespaceDeclarationSyntax)
            {
                lines.AddRange([$"namespace {space};", "", .. declaration]);
            }
            else
            {
                lines.AddRange([$"namespace {space}", "{", .. declaration.Select(line => line.Length == 0 ? line : "    " + line), "}"]);
            }

            return string.Join(newLine, lines) + newLine;
        }
    }

    // A directive inside a namespace may name another one from there, so its full name is written.
    private string WriteUsing(UsingDirectiveSyntax directive)
    {
        var text = directive.ToString().Trim();
        var target = directive.NamespaceOrType;
        var symbol = code.Compilation.GetSemanticModel(directive.SyntaxTree).GetSymbolInfo(target).Symbol;
        return symbol is INamespaceSymbol or INamedTypeSymbol && symbol.ToDisplayString() != target.ToString()
            ? text.Replace(target.ToString(), symbol.ToDisplayString(), StringComparison.Ordinal)
            : text;
    }

    // The bases and property types of the new class that are not the types that the interfaces mean.
    private List<int> FindWrongTypes(string text, InterfaceDeclarationSyntax source, List<ITypeSymbol> expected)
    {
        var tree = CSharpSyntaxTree.ParseText(text, (CSharpParseOptions)source.SyntaxTree.Options);
        var model = code.Compilation.AddSyntaxTrees(tree).GetSemanticModel(tree);
        var declaration = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var found = declaration.BaseList!.Types.Select(type => type.Type)
            .Concat(declaration.Members.OfType<PropertyDeclarationSyntax>().Select(property => property.Type))
            .Select(type => model.GetTypeInfo(type).Type)
            .ToList();
        return Enumerable.Range(0, expected.Count)
            .Where(index => !IsUnknown(expected[index])
                && found[index]?.ToDisplayString(GlobalNames) != expected[index].ToDisplayString(GlobalNames))
            .ToList();
    }

    private static bool IsUnknown(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsUnknown(array.ElementType),
        INamedTypeSymbol named => named.TypeKind == TypeKind.Error || named.TypeArguments.Any(IsUnknown),
        _ => type.TypeKind == TypeKind.Error,
    };

    // A namespace and those around it.
    private static IEnumerable<INamespaceSymbol> Around(INamespaceSymbol space)
    {
        for (var current = space; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
        {
            yield return current;
        }
    }

    // Next to the interface, or in the folder with the most files of another namespace.
    private string FindPath(string space, string name, string source, bool isNextToInterface)
    {
        var folders = code.Usage.DeclaredTypes
            .Where(type => type.ContainingNamespace.ToDisplayString() == space)
            .SelectMany(type => type.DeclaringSyntaxReferences.Select(reference => reference.SyntaxTree.FilePath))
            .Distinct()
            .GroupBy(Directory)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.Key)
            .ToList();
        var own = Directory(source);
        var found = isNextToInterface || folders.Count == 0 ? own : folders[0];
        return found.Length == 0 ? $"{name}.cs" : $"{found}/{name}.cs";

        static string Directory(string file) => file.Contains('/', StringComparison.Ordinal) ? file[..file.LastIndexOf('/')] : string.Empty;
    }

    private bool Exists(string path)
    {
        var directory = Path.Combine(folder, Path.GetDirectoryName(path) ?? string.Empty);
        return System.IO.Directory.Exists(directory)
            && System.IO.Directory.EnumerateFileSystemEntries(directory)
                .Any(entry => Path.GetFileName(entry).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
    }

    // The name of the project file of a new file, if that project lists the files that it compiles.
    private string? FindProjectFile(string path)
    {
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(Path.Combine(folder, path)))!);
            directory != null;
            directory = directory.Parent)
        {
            var projects = directory.Exists ? directory.GetFiles("*.csproj") : [];
            if (projects.Length > 0)
            {
                return projects.FirstOrDefault(project => File.ReadAllText(project.FullName).Contains("<Compile Include=", StringComparison.Ordinal))?.Name;
            }
        }

        return null;
    }
}
