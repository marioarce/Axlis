using Axlis.Migration.Catalog;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>A property to convert.</summary>
/// <param name="Syntax">The property.</param>
/// <param name="Field">The field that it reads.</param>
/// <param name="Reader">The code that reads the field.</param>
/// <param name="HidesMember">Whether the new base class has a member with the same name.</param>
internal sealed record PropertyEdit(PropertyDeclarationSyntax Syntax, CatalogField Field, FieldReader Reader, bool HidesMember = false)
{
    /// <summary>Whether the property asks for the stored text of a rich text field.</summary>
    public bool ReadsStoredText { get; init; }

    /// <summary>Whether the property is converted already, and only its code changes.</summary>
    public bool IsAgain { get; init; }
}

/// <summary>A class, or one part of a partial class, to convert.</summary>
/// <param name="Syntax">The class.</param>
/// <param name="TemplateId">The template, for the part that gets the attribute.</param>
/// <param name="BaseClass">The name of the new base class, or <c>null</c> when this part does not change it.</param>
/// <param name="OldBaseClass">The base class to replace, or <c>null</c> when this part names none.</param>
/// <param name="Properties">The properties to convert.</param>
/// <param name="Removed">The properties that the new base class already has.</param>
/// <param name="Unmapped">The properties that stay and only lose their Glass Mapper attributes.</param>
internal sealed record ClassEdit(
    ClassDeclarationSyntax Syntax,
    Guid? TemplateId,
    string? BaseClass,
    BaseTypeSyntax? OldBaseClass,
    IReadOnlyList<PropertyEdit> Properties,
    IReadOnlyList<PropertyDeclarationSyntax> Removed,
    IReadOnlyList<PropertyDeclarationSyntax>? Unmapped = null);

/// <summary>Changes the text of the classes in one file, and nothing else.</summary>
internal sealed class ClassEditor(CompilationUnitSyntax root, SemanticModel model, FileNames names)
{
    private const string DefaultStep = "    ";

    private readonly string _text = root.SyntaxTree.ToString();
    private readonly TextEdits _edits = new();

    // The '#if' blocks that all changed classes are in.
    private HashSet<int> _conditions = [];

    /// <summary>The changes that <see cref="Apply"/> made.</summary>
    public IReadOnlyList<(int Start, int End, string Text)> Changes => _edits.All;

    /// <summary>The Glass Mapper attributes of a class and of the properties to convert.</summary>
    public static IEnumerable<AttributeSyntax> GetOldAttributes(ClassEdit edit, SemanticModel model)
        => edit.Properties.Where(property => !property.IsAgain).Select(property => property.Syntax).Concat(edit.Removed).Concat(edit.Unmapped ?? [])
            .Select(property => property.AttributeLists)
            .Prepend(edit.Syntax.AttributeLists)
            .SelectMany(lists => lists)
            .SelectMany(list => list.Attributes)
            .Where(attribute => IsOld(attribute, model));

    /// <summary>Why the text of a property cannot be changed, or <c>null</c>.</summary>
    public static string? FindProblem(PropertyDeclarationSyntax property)
        => property.DescendantTrivia()
            .Where(trivia => trivia.SpanStart >= property.Identifier.Span.End && trivia.Span.End < property.Span.End)
            .Any(IsCommentOrDirective)
                ? "There is a comment or a directive inside the property, and it would be lost."
                : null;

    /// <summary>Why the brackets of an attribute cannot be changed, or <c>null</c>.</summary>
    public static string? FindProblem(AttributeListSyntax list)
        => list.DescendantTrivia()
            .Where(trivia => trivia.SpanStart > list.SpanStart && trivia.Span.End < list.Span.End)
            .Any(IsCommentOrDirective)
                ? "There is a comment or a directive inside the brackets of an attribute, and it would be lost."
                : null;

    private static bool IsCommentOrDirective(SyntaxTrivia trivia)
        => !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia);

    /// <summary>Makes the new text of the file.</summary>
    public string Apply(IEnumerable<ClassEdit> classes)
    {
        var all = classes.ToList();
        _conditions = all.Count == 0 ? [] : all
            .Select(edit => OpenConditions(edit.Syntax.SpanStart).AsEnumerable())
            .Aggregate((shared, next) => shared.Intersect(next))
            .ToHashSet();
        foreach (var edit in all)
        {
            Change(edit);
        }

        ChangeUsings();
        return _edits.Apply(_text);
    }

    private void Change(ClassEdit edit)
    {
        var attribute = edit.TemplateId is { } id ? $"{names.WriteAttribute("SitecoreTemplate")}(\"{id:B}\")" : null;
        ChangeAttributes(edit.Syntax, edit.Syntax.AttributeLists, "Glass.Mapper.Sc.Configuration.Attributes.SitecoreTypeAttribute", attribute);
        ChangeBaseClass(edit);

        var classIndent = GetIndent(edit.Syntax.SpanStart);
        foreach (var property in edit.Properties)
        {
            Change(property, classIndent);
        }

        foreach (var property in edit.Removed)
        {
            Remove(property);
        }

        foreach (var property in edit.Unmapped ?? [])
        {
            ChangeAttributes(property, property.AttributeLists, string.Empty, null);
        }
    }

    private void ChangeBaseClass(ClassEdit edit)
    {
        if (edit.BaseClass == null)
        {
            return;
        }

        if (edit.OldBaseClass != null)
        {
            _edits.Replace(edit.OldBaseClass.SpanStart, edit.OldBaseClass.Span.End, edit.BaseClass);
        }
        else if (edit.Syntax.BaseList is { } list)
        {
            _edits.Insert(list.Types[0].SpanStart, edit.BaseClass + ", ");
        }
        else
        {
            _edits.Insert(edit.Syntax.TypeParameterList?.Span.End ?? edit.Syntax.Identifier.Span.End, " : " + edit.BaseClass);
        }
    }

    private void Change(PropertyEdit edit, string classIndent)
    {
        var syntax = edit.Syntax;
        if (!edit.IsAgain)
        {
            ChangeDeclaration(edit);
        }

        if (edit.Reader.NeedsLinq)
        {
            names.Need("System.Linq");
        }

        var indent = GetIndent(syntax.SpanStart);
        var step = indent.Length > classIndent.Length && indent.StartsWith(classIndent, StringComparison.Ordinal) ? indent[classIndent.Length..] : DefaultStep;
        var setter = syntax.AccessorList?.Accessors.FirstOrDefault(accessor => accessor.Kind() is SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration);
        var setterText = setter == null ? null : string.Concat(setter.Modifiers.Select(modifier => modifier.Text + " ")) + setter.Keyword.Text;
        _edits.Replace(
            syntax.Identifier.Span.End,
            syntax.Span.End,
            PropertyBody.Write(syntax.Type.ToString(), edit.Reader, setterText, indent, step, GetNewLine(syntax.Span.End)));
    }

    // A converted property has its attribute and its modifiers already.
    private void ChangeDeclaration(PropertyEdit edit)
    {
        var syntax = edit.Syntax;
        var name = SymbolDisplay.FormatLiteral(edit.Field.Name, quote: true);
        ChangeAttributes(
            syntax,
            syntax.AttributeLists,
            "Glass.Mapper.Sc.Configuration.Attributes.SitecoreFieldAttribute",
            $"{names.WriteAttribute("SitecoreField")}({name}, FieldId = \"{edit.Field.Id:B}\")");

        if (edit.HidesMember && !syntax.Modifiers.Any(modifier => modifier.Kind() is SyntaxKind.NewKeyword or SyntaxKind.OverrideKeyword))
        {
            var next = syntax.Modifiers.FirstOrDefault(modifier => !SyntaxFacts.IsAccessibilityModifier(modifier.Kind()));
            _edits.Insert(next == default ? syntax.Type.SpanStart : next.SpanStart, "new ");
        }
    }

    // The documentation of the property goes with it, and so does one blank line in front.
    private void Remove(PropertyDeclarationSyntax property)
    {
        var start = property.GetLeadingTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
            .Select(trivia => (int?)trivia.FullSpan.Start)
            .FirstOrDefault() ?? property.SpanStart;
        var lineStart = GetLineStart(start);
        var blankStart = lineStart > 0 ? GetLineStart(lineStart - 1) : lineStart;
        var end = GetLineEnd(property.Span.End);
        var isAlone = IsFirstOnLine(start) && string.IsNullOrWhiteSpace(_text[property.Span.End..end]);
        if (isAlone && blankStart < lineStart && string.IsNullOrWhiteSpace(_text[blankStart..lineStart]))
        {
            _edits.Replace(blankStart, lineStart, string.Empty);
        }

        RemoveWithLine(start, property.Span.End);
    }

    private void ChangeAttributes(MemberDeclarationSyntax owner, SyntaxList<AttributeListSyntax> lists, string replaced, string? attribute)
    {
        foreach (var list in lists)
        {
            var kept = new List<string>();
            var changed = false;
            foreach (var current in list.Attributes)
            {
                if (!IsOld(current, model))
                {
                    kept.Add(current.ToString());
                    continue;
                }

                changed = true;
                if (attribute != null && KnownLibraries.Is(GetClass(current, model), replaced))
                {
                    kept.Add(attribute);
                    attribute = null;
                }
            }

            if (kept.Count == 0)
            {
                RemoveWithLine(list.SpanStart, list.Span.End);
            }
            else if (changed)
            {
                _edits.Replace(list.Attributes[0].SpanStart, list.Attributes[^1].Span.End, string.Join(", ", kept));
            }
        }

        if (attribute != null)
        {
            var isFirstOnLine = IsFirstOnLine(owner.SpanStart);
            _edits.Insert(owner.SpanStart, $"[{attribute}]" + (isFirstOnLine ? GetNewLine(owner.SpanStart) + GetIndent(owner.SpanStart) : " "));
        }
    }

    private void ChangeUsings()
    {
        var added = names.NewUsings.ToList();
        foreach (var old in names.OldUsings)
        {
            RemoveWithLine(old.SpanStart, old.Span.End);
        }

        var all = root.Usings.Count > 0
            ? root.Usings
            : root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<BaseNamespaceDeclarationSyntax>()
                .FirstOrDefault(space => space.Usings.Count > 0)?.Usings ?? default;
        var plain = all.Where(directive => FileNames.IsPlain(directive) && !names.OldUsings.Contains(directive)).ToList();
        // An import that not every build sees cannot be the place for one that the classes need.
        var kept = plain.Where(directive => OpenConditions(directive.SpanStart).All(_conditions.Contains)).ToList();
        if (added.Count == 0)
        {
            return;
        }

        if (kept.Count == 0)
        {
            var start = all.Count > 0 ? GetStartOfImports(all[0]) : GetStartOfCode();
            var lines = string.Concat(added.Order(NamespaceOrder.SystemFirst).Select(name => $"{GetIndent(start)}using {name};{GetNewLine(start)}"));
            _edits.Insert(start, lines + (all.Count > 0 ? string.Empty : GetNewLine(start)));
            return;
        }

        var order = NamespaceOrder.Find(kept.Select(FileNames.GetNamespace).ToList());
        foreach (var name in added.Order(order ?? NamespaceOrder.SystemFirst))
        {
            var next = order == null ? null : kept.Find(directive => order.Compare(FileNames.GetNamespace(directive), name) > 0);
            if (next != null)
            {
                _edits.Insert(next.SpanStart, $"using {name};{GetNewLine(next.SpanStart)}{GetIndent(next.SpanStart)}");
            }
            else
            {
                var last = kept[^1];
                var end = GetLineEnd(last.Span.End);
                _edits.Insert(end, $"{GetNewLine(last.SpanStart)}{GetIndent(last.SpanStart)}using {name};");
            }
        }
    }

    // Where the first import of a file goes. A file can start with a comment about its license. A comment of the
    // first class has to stay with the class. 'extern alias' and '#define' have to stay in front of the imports,
    // and attributes of the assembly behind them.
    private int GetStartOfCode()
    {
        var first = root.AttributeLists.FirstOrDefault() ?? (SyntaxNode?)root.Members.FirstOrDefault();
        var start = root.Externs.Count > 0 && first != null ? first.FullSpan.Start
            : first is AttributeListSyntax or BaseNamespaceDeclarationSyntax ? first.SpanStart
            : 0;
        return GetStartOfBlock(Math.Max(start, GetEndOfDefines()));
    }

    // The line of the first import, or of the '#if' around it that the classes are not in.
    private int GetStartOfImports(UsingDirectiveSyntax first) => GetLineStart(GetStartOfBlock(first.SpanStart));

    // A position, or the start of the '#if' around it that the classes are not in.
    private int GetStartOfBlock(int position)
    {
        var condition = OpenConditions(position).Cast<int?>().FirstOrDefault(start => !_conditions.Contains(start!.Value));
        return condition is { } found ? GetLineStart(found) : position;
    }

    // Behind the last '#define' or '#undef', and behind the '#endif' of the block around it when the block ends there.
    private int GetEndOfDefines()
    {
        var (end, depth, found) = (0, 0, false);
        var code = root.GetFirstToken(includeZeroWidth: true).SpanStart;
        foreach (var trivia in root.DescendantTrivia().TakeWhile(trivia => trivia.SpanStart < code))
        {
            if (trivia.IsKind(SyntaxKind.IfDirectiveTrivia))
            {
                depth++;
            }
            else if (trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia) && --depth == 0 && found)
            {
                end = trivia.FullSpan.End;
            }
            else if (trivia.IsKind(SyntaxKind.DefineDirectiveTrivia) || trivia.IsKind(SyntaxKind.UndefDirectiveTrivia))
            {
                (end, found) = (trivia.FullSpan.End, true);
            }
        }

        return end;
    }

    // Where each '#if' starts that is still open at a position, the outermost first.
    private List<int> OpenConditions(int position)
    {
        var open = new List<int>();
        foreach (var trivia in root.DescendantTrivia().TakeWhile(trivia => trivia.SpanStart < position))
        {
            if (trivia.IsKind(SyntaxKind.IfDirectiveTrivia))
            {
                open.Add(trivia.SpanStart);
            }
            else if (trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia) && open.Count > 0)
            {
                open.RemoveAt(open.Count - 1);
            }
        }

        return open;
    }

    private static bool IsOld(AttributeSyntax attribute, SemanticModel model) => KnownLibraries.LibraryOf(GetClass(attribute, model)) == ModelLibrary.Glass;

    // The known libraries declare the attributes without parameters, so most uses do not fit a constructor.
    private static INamedTypeSymbol? GetClass(AttributeSyntax attribute, SemanticModel model) => model.GetTypeInfo(attribute).Type as INamedTypeSymbol;

    // Removes the whole line when nothing else is on it.
    private void RemoveWithLine(int start, int end)
    {
        var lineEnd = GetLineEnd(end);
        if (IsFirstOnLine(start) && string.IsNullOrWhiteSpace(_text[end..lineEnd]))
        {
            _edits.Replace(GetLineStart(start), Math.Min(lineEnd + (lineEnd < _text.Length ? GetNewLine(end).Length : 0), _text.Length), string.Empty);
            return;
        }

        while (end < lineEnd && char.IsWhiteSpace(_text[end]))
        {
            end++;
        }

        _edits.Replace(start, end, string.Empty);
    }

    private int GetLineStart(int position) => _text.LastIndexOf('\n', Math.Max(position - 1, 0)) is var found && position > 0 ? found + 1 : 0;

    private int GetLineEnd(int position)
    {
        var end = _text.IndexOf('\n', position);
        return end < 0 ? _text.Length : end > position && _text[end - 1] == '\r' ? end - 1 : end;
    }

    private bool IsFirstOnLine(int position) => string.IsNullOrWhiteSpace(_text[GetLineStart(position)..position]);

    private string GetIndent(int position)
    {
        var start = GetLineStart(position);
        var end = start;
        while (end < _text.Length && _text[end] is ' ' or '\t')
        {
            end++;
        }

        return _text[start..end];
    }

    // The line ending of the line itself, because a file can have both kinds.
    private string GetNewLine(int position)
    {
        var end = _text.IndexOf('\n', position);
        end = end < 0 ? _text.IndexOf('\n') : end;
        return end > 0 && _text[end - 1] == '\r' ? "\r\n" : "\n";
    }
}
