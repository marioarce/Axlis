using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>What the code declares, and where it uses names of the known libraries.</summary>
internal sealed class LibraryUsage(UnclearList unclear)
{
    /// <summary>The classes and interfaces of the project.</summary>
    public HashSet<INamedTypeSymbol> DeclaredTypes { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>The calls to methods of an old library.</summary>
    public List<(ModelLibrary Library, string Method)> Calls { get; } = [];

    /// <summary>Every type that the code passes for a type parameter, such as <c>Banner</c> in <c>GetItem&lt;Banner&gt;()</c>.</summary>
    public List<(ITypeParameterSymbol Parameter, ITypeSymbol Argument, Location Location)> TypeArguments { get; } = [];

    /// <summary>The calls of <c>GlassBridge.Read</c>.</summary>
    public int BridgeReads { get; private set; }

    /// <summary>The types that Razor views name as their model.</summary>
    public List<(ITypeSymbol Type, Location Location)> ViewModels { get; } = [];

    /// <summary>Reads the code that <see cref="RazorViews"/> made for a view.</summary>
    public void ReadView(CompilationUnitSyntax view, SemanticModel model)
    {
        var type = view.Members.OfType<ClassDeclarationSyntax>().Single();
        foreach (var name in type.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            ReadName(name, model);
        }

        // A base class that is not from Glass Mapper says as much as "@model".
        var written = type.Members.OfType<FieldDeclarationSyntax>().FirstOrDefault()?.Declaration.Type
            ?? type.BaseList?.Types[0].Type.DescendantNodesAndSelf().OfType<GenericNameSyntax>()
                .FirstOrDefault(name => !IsFromGlass(FindSymbol(model.GetSymbolInfo(name)) as INamedTypeSymbol))?.TypeArgumentList.Arguments[0];

        if (written != null && model.GetTypeInfo(written).Type is { } found)
        {
            ViewModels.Add((found, written.GetLocation()));
        }
    }

    private static bool IsFromGlass(INamedTypeSymbol? type)
        => type != null && (KnownLibraries.LibraryOf(type) == ModelLibrary.Glass || IsFromGlass(type.BaseType));

    /// <summary>Reads one file.</summary>
    public void Read(CompilationUnitSyntax file, SemanticModel model, CancellationToken cancellationToken)
    {
        foreach (var node in file.DescendantNodes(node => node is not UsingDirectiveSyntax))
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (node)
            {
                case ClassDeclarationSyntax or InterfaceDeclarationSyntax or RecordDeclarationSyntax { RawKind: (int)SyntaxKind.RecordDeclaration }:
                    DeclaredTypes.Add((INamedTypeSymbol)model.GetDeclaredSymbol(node, cancellationToken)!);
                    break;
                case InvocationExpressionSyntax call:
                    ReadCall(call, file, model);
                    break;
                case SimpleNameSyntax name:
                    ReadName(name, model);
                    break;
            }
        }
    }

    private void ReadCall(InvocationExpressionSyntax call, CompilationUnitSyntax file, SemanticModel model)
    {
        var name = GetMethodName(call.Expression);
        if (name == null)
        {
            return;
        }

        if (FindSymbol(model.GetSymbolInfo(call)) is not IMethodSymbol found)
        {
            // Without type arguments the name alone says too little: many classes have a method "GetCurrentItem".
            if (name is GenericNameSyntax && FindSymbol(model.GetSymbolInfo(name)) == null)
            {
                ReportUnknown(name, KnownLibraries.FindByMethodName(name.Identifier.ValueText, file));
            }

            return;
        }

        var method = found.ReducedFrom ?? found;
        if (ModelReader.IsBridgeRead(call))
        {
            BridgeReads++;
        }

        if (KnownLibraries.LibraryOf(method) is ModelLibrary.Glass or ModelLibrary.Synthesis)
        {
            Calls.Add((KnownLibraries.LibraryOf(method)!.Value, $"{method.ContainingType.Name}.{method.Name}"));
        }

        // Written type arguments are read with the name. Here come those that the compiler finds from the values.
        if (found.IsGenericMethod && name is not GenericNameSyntax)
        {
            foreach (var (parameter, argument) in found.TypeParameters.Zip(found.TypeArguments))
            {
                var original = parameter.ReducedFrom ?? parameter.OriginalDefinition;
                if (argument.TypeKind != TypeKind.Error && !SymbolEqualityComparer.Default.Equals(argument, parameter))
                {
                    TypeArguments.Add((original, argument, name.GetLocation()));
                }
            }
        }
    }

    private void ReadName(SimpleNameSyntax name, SemanticModel model)
    {
        if (name.Parent is NameColonSyntax or NameEqualsSyntax)
        {
            return;
        }

        var symbol = name.Parent is AttributeSyntax attribute
            ? model.GetTypeInfo(attribute).Type is { TypeKind: not TypeKind.Error } type ? type : null
            : FindSymbol(model.GetSymbolInfo(name));

        if (symbol == null)
        {
            // Members of an unknown object are not types.
            if (name.Parent is not MemberAccessExpressionSyntax access || access.Expression == name)
            {
                ReportUnknown(name, KnownLibraries.FindByTypeName(name.Identifier.ValueText));
            }

            return;
        }

        if (name is GenericNameSyntax { IsUnboundGenericName: false } generic)
        {
            var parameters = symbol switch
            {
                IMethodSymbol method => (method.ReducedFrom ?? method).OriginalDefinition.TypeParameters,
                INamedTypeSymbol named => named.OriginalDefinition.TypeParameters,
                _ => [],
            };

            foreach (var (parameter, argument) in parameters.Zip(generic.TypeArgumentList.Arguments))
            {
                if (model.GetTypeInfo(argument).Type is { } passed)
                {
                    TypeArguments.Add((parameter, passed, argument.GetLocation()));
                }
            }
        }
    }

    private void ReportUnknown(SimpleNameSyntax name, IEnumerable<ModelLibrary> libraries)
    {
        var names = string.Join(" or ", libraries.Select(KnownLibraries.DisplayName));
        if (names.Length > 0)
        {
            unclear.Add(
                name.GetLocation(),
                $"'{name.Identifier.ValueText}' may come from {names}, but this file does not show it. It is not counted.");
        }
    }

    // The arguments of a call often have types from packages that are not there. Then no overload fits exactly,
    // but all candidates are the same method. A type name with several candidates stays unknown.
    private static ISymbol? FindSymbol(SymbolInfo info)
    {
        if (info.Symbol != null)
        {
            return info.Symbol;
        }

        var candidate = info.CandidateSymbols.FirstOrDefault();
        return info.CandidateReason == CandidateReason.Ambiguous && candidate is not IMethodSymbol ? null : candidate;
    }

    private static SimpleNameSyntax? GetMethodName(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name,
        MemberAccessExpressionSyntax access => access.Name,
        MemberBindingExpressionSyntax binding => binding.Name,
        _ => null,
    };
}
