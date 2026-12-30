using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the text of names and IDs in the code, also through constants and static fields.</summary>
internal sealed class ValueReader(CSharpCompilation compilation)
{
    private const int MaxSteps = 10;

    private readonly Dictionary<SyntaxTree, SemanticModel> _semanticModels = [];

    /// <summary>The value of an expression. If it is not in the scanned code, this is the expression itself.</summary>
    public string? Read(ExpressionSyntax expression)
        => (Find(expression, 0) ?? expression.ToString()) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;

    /// <summary>The class or interface that a type in the code names.</summary>
    public INamedTypeSymbol? GetTypeOf(TypeSyntax type)
        => GetSemanticModel(type.SyntaxTree).GetTypeInfo(type).Type?.OriginalDefinition as INamedTypeSymbol;

    private string? Find(ExpressionSyntax expression, int step)
    {
        var model = GetSemanticModel(expression.SyntaxTree);
        if (model.GetConstantValue(expression) is { HasValue: true } constant)
        {
            // An empty text stands for "no value", the same as a missing attribute argument.
            return constant.Value as string ?? string.Empty;
        }

        return expression switch
        {
            // new Guid("..."), new ID("...") and Guid.Parse("...")
            BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var argument] } => Find(argument.Expression, step),
            InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Parse" }, ArgumentList.Arguments: [var argument],
            } => Find(argument.Expression, step),
            IdentifierNameSyntax or MemberAccessExpressionSyntax when step < MaxSteps
                && FindInitializer(model.GetSymbolInfo(expression).Symbol) is { } initializer => Find(initializer, step + 1),
            _ => null,
        };
    }

    private static ExpressionSyntax? FindInitializer(ISymbol? symbol)
        => symbol is { IsStatic: true } ? symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() switch
        {
            VariableDeclaratorSyntax field => field.Initializer?.Value,
            PropertyDeclarationSyntax property => property.Initializer?.Value ?? property.ExpressionBody?.Expression,
            _ => null,
        }
        : null;

    private SemanticModel GetSemanticModel(SyntaxTree tree)
    {
        if (!_semanticModels.TryGetValue(tree, out var model))
        {
            _semanticModels[tree] = model = compilation.GetSemanticModel(tree);
        }

        return model;
    }
}
