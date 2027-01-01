using Axlis.Migration.Catalog;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axlis.Migration.Converting;

/// <summary>The code that reads a field as the type of a property, or the reason why there is none.</summary>
/// <param name="Expression">The expression, for example <c>GetField&lt;TextField&gt;("Title")</c>.</param>
/// <param name="KeepsObject">
/// Whether the property has to remember the first result. Code may change the object, and would not see that again
/// if every read made a new one.
/// </param>
/// <param name="NeedsLinq">Whether the expression uses <c>System.Linq</c>.</param>
/// <param name="Problem">Why the property cannot be converted.</param>
internal sealed record FieldReader(string Expression, bool KeepsObject = false, bool NeedsLinq = false, string? Problem = null)
{
    /// <summary>Whether the value comes from Glass Mapper, through the bridge.</summary>
    public bool UsesBridge { get; init; }

    private const string Collections = "System.Collections.Generic.";

    private static readonly string[] DateTypes = ["Date", "Datetime"];

    /// <summary>Finds the code for a property.</summary>
    /// <param name="type">The type of the property.</param>
    /// <param name="field">The field in the catalog.</param>
    /// <param name="readsStoredText">Whether the property asks for the stored text of a rich text field.</param>
    /// <param name="names">Finds classes and writes the names of types.</param>
    /// <param name="written">The type of the property, as the code has it.</param>
    /// <param name="readAs">The field type to read the field as, if the mapping file names another than its own.</param>
    public static FieldReader Create(
        ITypeSymbol type, CatalogField field, bool readsStoredText, ITypeNames names, string written, string? readAs = null)
    {
        readAs ??= field.Type;
        var kind = FieldTypes.GetKind(readAs);
        if (kind == FieldKind.Unknown)
        {
            return Blocked($"The catalog has no type for the field '{field.Name}'. Export the catalog again.");
        }

        var isNullable = type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        var valueType = isNullable ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
        var name = SymbolDisplay.FormatLiteral(field.Name, quote: true);
        switch (valueType.SpecialType)
        {
            case SpecialType.System_String:
                return new($"GetField<{names.WriteFieldClass("TextField")}>({name})" + (kind is FieldKind.Text or FieldKind.RichText && !readsStoredText ? "" : ".RawValue"));

            // BooleanField gives false for an empty field.
            case SpecialType.System_Boolean when kind == FieldKind.Checkbox:
                var read = $"GetField<{names.WriteFieldClass("BooleanField")}>({name})";
                return new(isNullable ? $"string.IsNullOrEmpty({read}.RawValue) ? (bool?)null : {read}.Value" : read);

            case SpecialType.System_Int32 when kind is FieldKind.Number or FieldKind.Text:
                return new($"GetField<{names.WriteFieldClass("IntegerField")}>({name})");

            case SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single when kind is FieldKind.Number or FieldKind.Text:
                return new($"GetField<{names.WriteFieldClass("NumberField")}>({name})");

            case SpecialType.System_Boolean or SpecialType.System_Int32
                or SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single:
                return DoesNotFit(type, field);
        }

        if (valueType.SpecialType == SpecialType.System_DateTime)
        {
            return CreateDate(type, isNullable, field, readAs, name, names);
        }

        if (type.ToDisplayString() == "System.Collections.Specialized.NameValueCollection")
        {
            return kind == FieldKind.NameValueList ? new($"GetField<{names.WriteFieldClass("NameValueListField")}>({name}).Value", KeepsObject: true) : DoesNotFit(type, field);
        }

        return ModelReader.GetElementType(type) is { } element
            ? CreateList(type, element, field, name, kind, FieldTypes.IsKnown(readAs), names, written)
            : CreateReference(type, field, name, kind, FieldTypes.IsKnown(readAs), names, written);
    }

    /// <summary>The code for a type that Axlis.ORM has no form for: Glass Mapper makes the value.</summary>
    public static FieldReader FromBridge(string bridge, string written)
        => new($"{bridge}.Read<{written}>(this)", KeepsObject: true) { UsesBridge = true };

    // Glass Mapper gives a UTC date in the time of the server, which is a setting of Sitecore and not of the
    // computer. DateUtil changes a UTC date only, as Glass Mapper does.
    private static FieldReader CreateDate(
        ITypeSymbol type, bool isNullable, CatalogField field, string readAs, string name, ITypeNames names)
    {
        if (!DateTypes.Contains(readAs.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return DoesNotFit(type, field);
        }

        const string ToServerTime = "global::Sitecore.DateUtil.ToServerTime";
        var read = $"GetField<{names.WriteFieldClass("DateField")}>({name})";
        if (!isNullable)
        {
            return new($"{ToServerTime}({read})");
        }

        var valueType = names.Write(((INamedTypeSymbol)type).TypeArguments[0]);
        return new($"{read}.Value is {valueType} date ? {ToServerTime}(date) : ({valueType}?)null");
    }

    private static FieldReader CreateReference(
        ITypeSymbol type, CatalogField field, string name, FieldKind kind, bool isKnown, ITypeNames names, string written)
        => names.FindClass(type, out var problem) is not { } model ? NoClass(problem, names, written)
            // A type that is not known, such as one of the project itself: Glass Mapper goes on to read it.
            : !isKnown ? FromBridge(names.WriteBridge(), written)
            : kind != FieldKind.Reference ? DoesNotFit(type, field)
            : new($"GetField<{names.WriteFieldClass("ItemReferenceField")}>({name}).AsItem<{names.Write(model)}>()");

    private static FieldReader CreateList(
        ITypeSymbol type, ITypeSymbol element, CatalogField field, string name, FieldKind kind, bool isKnown, ITypeNames names,
        string written)
    {
        // As<T>() gives a list that cannot be changed, and the same one every time.
        var copy = type switch
        {
            IArrayTypeSymbol { Rank: 1 } => "ToArray",
            _ => type.OriginalDefinition.ToDisplayString() switch
            {
                Collections + "IEnumerable<T>" or Collections + "IReadOnlyList<T>" or Collections + "IReadOnlyCollection<T>" => "",
                Collections + "List<T>" or Collections + "IList<T>" or Collections + "ICollection<T>" => "ToList",
                _ => null,
            },
        };
        if (names.FindClass(element, out var problem) is not { } model)
        {
            return NoClass(problem, names, written);
        }

        // Axlis.ORM makes no other kind of list, and cannot read one from a field type that it does not know,
        // such as a list field of the project itself. Glass Mapper goes on to do it.
        if (copy == null || !isKnown)
        {
            return FromBridge(names.WriteBridge(), written);
        }

        if (kind != FieldKind.ReferenceList)
        {
            return DoesNotFit(type, field);
        }

        // List<Style> is no List<IStyle>, so a list of an interface needs the interface as its type.
        var expression = $"GetField<{names.WriteFieldClass("MultilistField")}>({name}).As<{names.Write(model)}>()";
        var cast = SymbolEqualityComparer.Default.Equals(element, model) ? "" : $"<{names.Write(element)}>";
        return copy.Length == 0 ? new(expression) : new($"{expression}.{copy}{cast}()", KeepsObject: true, NeedsLinq: true);
    }

    // Without a problem there is no Axlis class for the type, and Glass Mapper goes on to make it.
    private static FieldReader NoClass(string? problem, ITypeNames names, string written)
        => problem == null ? FromBridge(names.WriteBridge(), written) : Blocked(problem);

    private static FieldReader Blocked(string problem) => new("", Problem: problem);

    private static FieldReader DoesNotFit(ITypeSymbol type, CatalogField field)
        => Blocked($"The type '{type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}' does not fit the field '{field.Name}' of the type '{field.Type}'. Maybe the template is wrong.");
}

/// <summary>What <see cref="FieldReader"/> needs to know about the types of the project.</summary>
internal interface ITypeNames
{
    /// <summary>Finds the class that stands for a model or its interface.</summary>
    /// <param name="type">The type.</param>
    /// <param name="problem">Why the class cannot be used. It is <c>null</c> when the type has no Axlis class.</param>
    INamedTypeSymbol? FindClass(ITypeSymbol type, out string? problem);

    /// <summary>Writes the name of a type so that the file understands it.</summary>
    string Write(ITypeSymbol type);

    /// <summary>Writes the name of a field class of Axlis.ORM so that the file understands it.</summary>
    /// <param name="name">The name of the class, for example <c>TextField</c>.</param>
    string WriteFieldClass(string name);

    /// <summary>Writes the name of the class of the bridge so that the file understands it.</summary>
    string WriteBridge();
}
