using System.Text.Json.Serialization;

namespace Axlis.Migration.Scanning;

/// <summary>What <see cref="CodeScanner"/> found in a folder. Lists have a fixed order.</summary>
public sealed class ScanReport
{
    /// <summary>The number of <c>.cs</c> files that were read.</summary>
    public required int Files { get; init; }

    /// <summary>The number of <c>.cshtml</c> files whose model was read.</summary>
    public required int Views { get; init; }

    /// <summary>The model classes and interfaces.</summary>
    public required IReadOnlyList<ScannedModel> Models { get; init; }

    /// <summary>The types of the model properties, with the number of properties of each type.</summary>
    public required IReadOnlyList<PropertyTypeCount> PropertyTypes { get; init; }

    /// <summary>The methods of the old libraries that the code calls, with the number of calls.</summary>
    public required IReadOnlyList<LibraryCallCount> LibraryCalls { get; init; }

    /// <summary>Calls of <c>GlassBridge.Read</c>, which need Glass Mapper.</summary>
    public int BridgeReads { get; init; }

    /// <summary>What the source code alone does not answer. A person has to look at these.</summary>
    public required IReadOnlyList<UnclearCode> Unclear { get; init; }

    /// <summary>The names of all classes and interfaces in the folder, also of those that are not models.</summary>
    internal IReadOnlySet<string> DeclaredTypes { get; init; } = new HashSet<string>();
}

/// <summary>The library that a model class is written for.</summary>
public enum ModelLibrary
{
    /// <summary>Glass Mapper.</summary>
    Glass,

    /// <summary>Synthesis.</summary>
    Synthesis,

    /// <summary>Axlis.ORM. The class is already converted.</summary>
    Axlis,

    /// <summary>More than one of the libraries uses the class.</summary>
    Mixed,
}

/// <summary>A place in the source code.</summary>
/// <param name="File">The path from the scanned folder, with <c>/</c> as separator.</param>
/// <param name="Line">The line. The first line is 1.</param>
public sealed record CodeLocation(string File, int Line);

/// <summary>A model class or interface.</summary>
public sealed class ScannedModel
{
    /// <summary>The name with its namespace.</summary>
    public required string Name { get; init; }

    /// <summary>The library that the model is written for.</summary>
    public required ModelLibrary Library { get; init; }

    /// <summary>Whether this is an interface and not a class.</summary>
    public required bool IsInterface { get; init; }

    /// <summary>Where the model is declared. For a partial class this is one of the places.</summary>
    public required CodeLocation Location { get; init; }

    /// <summary>Whether the class already derives from the item classes of Axlis.ORM.</summary>
    public required bool IsConverted { get; init; }

    /// <summary>
    /// The template ID in the attribute of the model or of its interface. Without a value in the scanned code, this
    /// is the expression, for example <c>TemplateIds.Banner</c>.
    /// </summary>
    public string? TemplateId { get; init; }

    /// <summary>The other models that this model derives from or implements, directly or through another one.</summary>
    public required IReadOnlyList<string> BaseModels { get; init; }

    /// <summary>
    /// Whether the scanned code does not have a base class of the model. The model can then have more properties.
    /// </summary>
    public required bool HasUnknownBase { get; init; }

    /// <summary>
    /// The properties that read a field, also those of the base classes. Properties that Glass Mapper fills from the
    /// item itself, such as <c>Id</c> or <c>Children</c>, are left out.
    /// </summary>
    public required IReadOnlyList<ScannedField> Fields { get; init; }

    /// <summary>The own properties of the model whose type, or the type of whose elements, is a model.</summary>
    public required IReadOnlyList<ScannedReference> References { get; init; }

    /// <summary>
    /// The members with code that someone wrote, such as methods and calculated properties. A conversion has to
    /// keep them. Members of generated code are not listed.
    /// </summary>
    public required IReadOnlyList<string> OwnLogic { get; init; }

    /// <summary>Whether a property asks Glass Mapper for its value, with <c>GlassBridge.Read</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReadsThroughBridge { get; init; }

    /// <summary>Whether a view is typed to the model, or code asks the old library for it. A map does not count.</summary>
    internal bool IsAskedFor { get; init; }

    /// <summary>Whether a class of this interface is an Axlis class, so nothing is left to do for the interface.</summary>
    internal bool HasConvertedClass { get; init; }

    /// <summary>The interface that makes this class a model, when nothing asks for the class itself.</summary>
    internal string? ClassOf { get; init; }

    /// <summary>The classes of this interface, when there are several and none has the fitting name.</summary>
    internal IReadOnlyList<string> SeveralClasses { get; init; } = [];
}

/// <summary>A model property that reads a field.</summary>
/// <param name="Property">The name of the property.</param>
/// <param name="FieldName">The field name in the attribute of the property. Without one, the property has the name of its field.</param>
/// <param name="FieldId">The field ID in the attribute of the property.</param>
public sealed record ScannedField(string Property, string? FieldName = null, string? FieldId = null);

/// <summary>A model property that has another model as its type.</summary>
/// <param name="Property">The name of the property.</param>
/// <param name="Type">The model. For a collection, this is the type of its elements.</param>
/// <param name="IsInterface">Whether <paramref name="Type"/> is an interface.</param>
public sealed record ScannedReference(string Property, string Type, bool IsInterface);

/// <summary>How many model properties have a type.</summary>
/// <param name="Library">The library of the models.</param>
/// <param name="Type">
/// The type. <c>model</c> stands for any other model, and <c>list of models</c> for any collection of them.
/// </param>
/// <param name="Count">The number of properties.</param>
/// <param name="Resolved">
/// Whether the type is known. Otherwise <paramref name="Type"/> is only the text of the source code, usually
/// because the type comes from a package.
/// </param>
public sealed record PropertyTypeCount(ModelLibrary Library, string Type, int Count, bool Resolved);

/// <summary>How often the code calls a method of an old library.</summary>
/// <param name="Library">The library.</param>
/// <param name="Method">The type and the method, for example <c>IMvcContext.GetDataSourceItem</c>.</param>
/// <param name="Count">The number of calls.</param>
public sealed record LibraryCallCount(ModelLibrary Library, string Method, int Count);

/// <summary>Code that the scan cannot decide about.</summary>
/// <param name="Location">The place.</param>
/// <param name="Reason">What is not clear.</param>
/// <param name="Model">The name of the class with its namespace, if the question is whether that class is a model.</param>
public sealed record UnclearCode(CodeLocation Location, string Reason, string? Model = null);
