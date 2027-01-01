using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>
/// Decides which classes and interfaces are models. Synthesis and Axlis models have a base type of the library.
/// Glass Mapper can use any class, so its models are found through attributes, maps and the calls that ask for them.
/// </summary>
internal sealed class ModelFinder(LibraryUsage usage, UnclearList unclear)
{
    private readonly HashSet<INamedTypeSymbol> _glass = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeParameterSymbol> _glassParameters = new(SymbolEqualityComparer.Default);
    private readonly List<(INamedTypeSymbol Type, ITypeSymbol Outer, Location Location)> _innerTypes = [];
    private readonly Queue<INamedTypeSymbol> _newModels = new();
    private readonly Queue<ITypeParameterSymbol> _newParameters = new();

    /// <summary>The types that a view is typed to, or that code asks Glass Mapper for.</summary>
    public HashSet<INamedTypeSymbol> AskedFor { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>The class of each model interface that has one class, or one with the fitting name.</summary>
    public Dictionary<INamedTypeSymbol, INamedTypeSymbol> ClassOf { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>The classes of each model interface that has several, and none with the fitting name.</summary>
    public Dictionary<INamedTypeSymbol, List<INamedTypeSymbol>> SeveralClasses { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>The classes that are models only because of an interface, with that interface.</summary>
    public Dictionary<INamedTypeSymbol, INamedTypeSymbol> FoundByInterface { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>Finds the models, each with its library.</summary>
    /// <param name="knownModels">The names of models that the code does not have to show.</param>
    public Dictionary<INamedTypeSymbol, ModelLibrary> Find(IReadOnlySet<string> knownModels)
    {
        foreach (var type in usage.DeclaredTypes.Where(type => knownModels.Contains(type.ToDisplayString()) && GetLibraryOfBaseTypes(type) == null))
        {
            AddModel(type);
        }

        FindGlassModels();
        FindClassesOfInterfaces();

        var models = new Dictionary<INamedTypeSymbol, ModelLibrary>(SymbolEqualityComparer.Default);
        foreach (var type in usage.DeclaredTypes)
        {
            var library = GetLibraryOfBaseTypes(type);
            if (_glass.Contains(type))
            {
                library = library == null ? ModelLibrary.Glass : ModelLibrary.Mixed;
            }

            if (library != null)
            {
                models.Add(type, library.Value);
                ReportRepeatedDeclaration(type);
            }
            else
            {
                ReportPossibleModel(type);
            }
        }

        foreach (var (type, outer, location) in _innerTypes.Where(inner => !models.ContainsKey(inner.Type)))
        {
            unclear.Add(
                location,
                $"'{type.Name}' is used by Glass Mapper inside '{outer.ToDisplayString()}', so it may be a model. It is not counted.",
                type);
        }

        foreach (var (view, _) in usage.ViewModels)
        {
            if (ToDeclaredType(view) is { } asked)
            {
                AskedFor.Add(asked);
            }
        }

        ReportOtherViewModels(models);
        return models;
    }

    // Glass Mapper makes its own object for an interface, so nothing asks for the class that a project has for it.
    // Axlis needs that class, and it is a model as if code asked for it.
    private void FindClassesOfInterfaces()
    {
        var creatable = usage.DeclaredTypes.Where(CanCreate).ToList();
        var isFound = true;
        while (isFound)
        {
            isFound = false;
            ClassOf.Clear();
            SeveralClasses.Clear();
            var interfaces = _glass
                .Where(type => type.TypeKind == TypeKind.Interface && GetLibraryOfBaseTypes(type) == null)
                .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal)
                .ToList();
            foreach (var @interface in interfaces)
            {
                var classes = creatable
                    .Where(type => type.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default)
                        && !type.AllInterfaces.Any(other => interfaces.Contains(other, SymbolEqualityComparer.Default)
                            && other.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default)))
                    .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal)
                    .ToList();
                var name = @interface.Name.Length > 1 && @interface.Name[0] == 'I' ? @interface.Name[1..] : @interface.Name;
                var named = classes.Where(type => type.Name == name).ToList();
                var found = classes.Count == 1 ? classes[0] : named.Count == 1 ? named[0] : null;
                if (found != null)
                {
                    ClassOf.Add(@interface, found);
                    // A class of another library is a model already.
                    if (GetLibraryOfBaseTypes(found) == null && !_glass.Contains(found))
                    {
                        FoundByInterface.Add(found, @interface);
                        AddModel(found);
                        isFound = true;
                    }
                }
                else if (classes.Count > 1)
                {
                    SeveralClasses.Add(@interface, classes);
                }
            }

            FollowReferences(usage.TypeArguments.ToLookup(entry => entry.Parameter, SymbolEqualityComparer.Default));
        }
    }

    // A service or a wrapper does not get in by accident: such a class usually needs something to be created.
    private static bool CanCreate(INamedTypeSymbol type)
        => type is { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false }
            && type.InstanceConstructors.Any(constructor => constructor is { Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public });

    private static ModelLibrary? GetLibraryOfBaseTypes(INamedTypeSymbol type)
    {
        var libraries = GetBaseTypes(type).Concat(type.AllInterfaces)
            .Select(ancestor =>
                KnownLibraries.Is(ancestor, "Synthesis.IStandardTemplateItem") ? ModelLibrary.Synthesis
                : KnownLibraries.Is(ancestor, "Axlis.ORM.IExtendedItem") ? ModelLibrary.Axlis
                : (ModelLibrary?)null)
            .Append(HasAttribute(type, KnownLibraries.SynthesisTemplate) ? ModelLibrary.Synthesis : null)
            .OfType<ModelLibrary>()
            .Distinct()
            .ToList();

        return libraries.Count switch
        {
            0 => null,
            1 => libraries[0],
            _ => ModelLibrary.Mixed,
        };
    }

    private void FindGlassModels()
    {
        foreach (var type in usage.DeclaredTypes.Where(HasGlassAttribute))
        {
            AddModel(type);
        }

        var arguments = usage.TypeArguments.ToLookup(entry => entry.Parameter, SymbolEqualityComparer.Default);
        foreach (var parameter in usage.TypeArguments.Select(entry => entry.Parameter))
        {
            if (KnownLibraries.LibraryOf(parameter) == ModelLibrary.Glass)
            {
                AddParameter(parameter);
            }
        }

        FollowReferences(arguments);

        // A controller can pass any class to a view, so the view alone does not make it a Glass Mapper model.
        // With a model as its base there is little doubt. Each one found this way can be the base of another.
        while (usage.ViewModels.Select(view => ToDeclaredType(view.Type)).FirstOrDefault(IsNewModelOfView) is { } model)
        {
            AddModel(model);
            FollowReferences(arguments);
        }

        ReportUnusedParameters(arguments);
    }

    private bool IsNewModelOfView(INamedTypeSymbol? type) => type != null && !_glass.Contains(type) && FindGlassBase(type) != null;

    private void FollowReferences(ILookup<ISymbol?, (ITypeParameterSymbol Parameter, ITypeSymbol Argument, Location Location)> arguments)
    {
        while (_newModels.Count > 0 || _newParameters.Count > 0)
        {
            while (_newParameters.TryDequeue(out var parameter))
            {
                foreach (var (_, argument, location) in arguments[parameter])
                {
                    // A map describes a model, and does not ask for it.
                    if (!IsOfMap(parameter) && ToDeclaredType(argument) is { } asked)
                    {
                        AskedFor.Add(asked);
                    }

                    AddArgument(argument, location);
                }

                foreach (var same in FindSameParameters(parameter))
                {
                    AddParameter(same);
                }
            }

            while (_newModels.TryDequeue(out var model))
            {
                AddRelatedModels(model);
            }
        }
    }

    private static bool IsOfMap(ITypeParameterSymbol parameter)
    {
        var owner = parameter.DeclaringType ?? parameter.DeclaringMethod?.ContainingType;
        var space = owner?.ContainingNamespace.ToDisplayString();
        return KnownLibraries.LibraryOf(owner) == ModelLibrary.Glass
            && space is "Glass.Mapper.Sc.Maps" or "Glass.Mapper.Sc.Configuration.Fluent";
    }

    private void ReportUnusedParameters(ILookup<ISymbol?, (ITypeParameterSymbol Parameter, ITypeSymbol Argument, Location Location)> arguments)
    {
        foreach (var parameter in _glassParameters.Where(parameter => parameter.DeclaringSyntaxReferences.Length > 0))
        {
            var declaredByInterface = parameter.ContainingType.TypeKind == TypeKind.Interface;
            if (!declaredByInterface && !IsUsed(parameter, arguments))
            {
                unclear.Add(
                    parameter.Locations[0],
                    $"'{parameter.ContainingSymbol.Name}' passes '{parameter.Name}' to Glass Mapper, but no C# code in this folder shows which models it stands for.");
            }
        }
    }

    private bool IsUsed(
        ITypeParameterSymbol parameter,
        ILookup<ISymbol?, (ITypeParameterSymbol Parameter, ITypeSymbol Argument, Location Location)> arguments)
        => arguments.Contains(parameter) || FindSameParameters(parameter).Any(same => arguments.Contains(same));

    private void AddArgument(ITypeSymbol argument, Location location)
    {
        AddInnerTypes(argument, location);
        var type = ModelReader.GetElementType(argument) ?? argument;
        switch (type)
        {
            case ITypeParameterSymbol parameter:
                AddParameter(parameter);
                break;
            case IErrorTypeSymbol:
                unclear.Add(location, $"'{type.Name}' is used as a Glass Mapper model, but this folder does not have its class.");
                break;
            case INamedTypeSymbol named:
                AddModel(named);
                break;
        }
    }

    /// <summary>Remembers classes such as <c>Banner</c> in <c>Lazy&lt;Banner&gt;</c>. Collections are left out.</summary>
    private void AddInnerTypes(ITypeSymbol outer, Location location)
    {
        foreach (var type in GetInnerTypes(ModelReader.GetElementType(outer) ?? outer).Where(usage.DeclaredTypes.Contains))
        {
            _innerTypes.Add((type, outer, location));
        }
    }

    /// <summary>The classes inside the type arguments of a type, at any depth.</summary>
    private static IEnumerable<INamedTypeSymbol> GetInnerTypes(ITypeSymbol outer)
    {
        var pending = new Queue<ITypeSymbol>(GetTypeArguments(outer));
        while (pending.TryDequeue(out var type))
        {
            if (type is INamedTypeSymbol named)
            {
                yield return named.OriginalDefinition;
            }

            foreach (var argument in GetTypeArguments(type))
            {
                pending.Enqueue(argument);
            }
        }

        static IEnumerable<ITypeSymbol> GetTypeArguments(ITypeSymbol type) => type switch
        {
            IArrayTypeSymbol array => [array.ElementType],
            INamedTypeSymbol generic => generic.TypeArguments,
            _ => [],
        };
    }

    private void AddModel(INamedTypeSymbol type)
    {
        if (ToDeclaredType(type) is { } declared && _glass.Add(declared))
        {
            _newModels.Enqueue(declared);
        }
    }

    /// <summary>The class or interface of the project that a type or a collection stands for.</summary>
    private INamedTypeSymbol? ToDeclaredType(ITypeSymbol type)
        => (ModelReader.GetElementType(type) ?? type).OriginalDefinition is INamedTypeSymbol named && usage.DeclaredTypes.Contains(named)
            ? named
            : null;

    private void AddParameter(ITypeParameterSymbol parameter)
    {
        parameter = parameter.OriginalDefinition;
        if (_glassParameters.Add(parameter))
        {
            _newParameters.Enqueue(parameter);
        }
    }

    // Glass Mapper also fills inherited properties, and makes models for properties that have a model type.
    private void AddRelatedModels(INamedTypeSymbol model)
    {
        if (GetLibraryOfBaseTypes(model) != null)
        {
            return;
        }

        IEnumerable<INamedTypeSymbol> related = model.TypeKind == TypeKind.Interface
            ? model.AllInterfaces
            : GetBaseTypes(model);

        foreach (var type in related)
        {
            AddModel(type);
        }

        foreach (var property in ModelReader.GetFieldProperties(model, ModelLibrary.Glass))
        {
            AddInnerTypes(property.Type, property.Locations[0]);
            if ((ModelReader.GetElementType(property.Type) ?? property.Type) is INamedTypeSymbol type && GetLibraryOfBaseTypes(type) == null)
            {
                AddModel(type);
            }
        }
    }

    /// <summary>The type parameters of base classes, interfaces and overridden methods that stand for the same type.</summary>
    private static IEnumerable<ITypeParameterSymbol> FindSameParameters(ITypeParameterSymbol parameter)
    {
        if (parameter.DeclaringMethod is { } method)
        {
            for (var overridden = method.OverriddenMethod; overridden != null; overridden = overridden.OverriddenMethod)
            {
                yield return overridden.OriginalDefinition.TypeParameters[parameter.Ordinal];
            }

            foreach (var declared in method.ContainingType.AllInterfaces.SelectMany(type => type.GetMembers().OfType<IMethodSymbol>()))
            {
                if (declared.Arity == method.Arity
                    && SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(declared), method))
                {
                    yield return declared.OriginalDefinition.TypeParameters[parameter.Ordinal];
                }
            }
        }
        else if (parameter.DeclaringType is { } type)
        {
            foreach (var ancestor in GetBaseTypes(type).Concat(type.AllInterfaces))
            {
                foreach (var (declared, argument) in ancestor.OriginalDefinition.TypeParameters.Zip(ancestor.TypeArguments))
                {
                    if (SymbolEqualityComparer.Default.Equals(argument, parameter))
                    {
                        yield return declared;
                    }
                }
            }
        }
    }

    private void ReportPossibleModel(INamedTypeSymbol type)
    {
        if (FindGlassBase(type) is { } ancestor)
        {
            unclear.Add(
                type.Locations[0],
                $"'{type.Name}' has the Glass Mapper model '{ancestor.Name}' as a base, but nothing shows that Glass Mapper uses '{type.Name}' itself. It is not counted.",
                type);
        }
    }

    private INamedTypeSymbol? FindGlassBase(INamedTypeSymbol type)
        => type.Interfaces.Append(type.BaseType)
            .OfType<INamedTypeSymbol>()
            .Select(ancestor => ancestor.OriginalDefinition)
            .FirstOrDefault(_glass.Contains);

    // One entry for each class is enough, also when many views use it.
    private void ReportOtherViewModels(Dictionary<INamedTypeSymbol, ModelLibrary> models)
    {
        var reported = _innerTypes.Select(inner => inner.Type.ToDisplayString()).ToHashSet(StringComparer.Ordinal);
        foreach (var (view, location) in usage.ViewModels)
        {
            var element = ModelReader.GetElementType(view) ?? view;
            foreach (var type in GetInnerTypes(element).Prepend(element.OriginalDefinition).OfType<INamedTypeSymbol>())
            {
                var isDeclared = usage.DeclaredTypes.Contains(type);
                var reason = isDeclared
                    ? "but nothing shows whether Glass Mapper or a controller creates it. It is not counted"
                    : "but this folder does not have its class, or the view does not show its namespace";

                var isUnclear = isDeclared ? !models.ContainsKey(type) : type is IErrorTypeSymbol { Name.Length: > 0 };
                if (isUnclear && reported.Add(type.ToDisplayString()))
                {
                    unclear.Add(location, $"'{type.Name}' is the model of a view, {reason}.", isDeclared ? type : null);
                }
            }
        }
    }

    private void ReportRepeatedDeclaration(INamedTypeSymbol type)
    {
        var declarations = type.DeclaringSyntaxReferences;
        if (declarations.Length > 1 && !declarations.All(declaration => ModelReader.IsPartial((TypeDeclarationSyntax)declaration.GetSyntax())))
        {
            unclear.Add(
                type.Locations[0],
                $"'{type.ToDisplayString()}' is declared more than once, maybe in different projects. It is counted once.");
        }
    }

    private static bool HasGlassAttribute(INamedTypeSymbol type)
        => type.GetAttributes()
            .Concat(type.GetMembers().OfType<IPropertySymbol>().SelectMany(property => property.GetAttributes()))
            .Any(attribute => KnownLibraries.LibraryOf(attribute.AttributeClass) == ModelLibrary.Glass);

    private static bool HasAttribute(INamedTypeSymbol type, string fullName)
        => type.GetAttributes().Any(attribute => KnownLibraries.Is(attribute.AttributeClass, fullName));

    private static IEnumerable<INamedTypeSymbol> GetBaseTypes(INamedTypeSymbol type)
    {
        for (var ancestor = type.BaseType; ancestor != null; ancestor = ancestor.BaseType)
        {
            yield return ancestor;
        }
    }
}
