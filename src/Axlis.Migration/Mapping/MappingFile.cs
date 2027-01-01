using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;

namespace Axlis.Migration.Mapping;

/// <summary>
/// The file that links the models of a project to their templates, with the decisions of people. It belongs in source
/// control. The same content always gives the same text.
/// </summary>
public sealed class MappingFile
{
    /// <summary>The usual name of the file.</summary>
    public const string DefaultName = "axlis-migration.json";

    /// <summary>Creates the content of a mapping file.</summary>
    /// <param name="source">The folder with the code. A path in the file starts at the folder of the file.</param>
    /// <param name="catalog">The template catalog.</param>
    /// <param name="models">The models, in any order.</param>
    /// <param name="baseClasses">The new base classes that people wrote for old ones.</param>
    /// <param name="implementations">The classes that people chose for interfaces.</param>
    /// <param name="fieldTypes">The field types of the project, each with the known type that it behaves like.</param>
    /// <exception cref="MappingFormatException">A value is missing or not known, or something is listed twice.</exception>
    public MappingFile(
        string source,
        string catalog,
        IEnumerable<MappedModel> models,
        IEnumerable<BaseClassMapping>? baseClasses = null,
        IEnumerable<ChosenClass>? implementations = null,
        IEnumerable<FieldTypeAlias>? fieldTypes = null)
    {
        ArgumentNullException.ThrowIfNull(models);
        Source = Require(source, "The mapping file has no source.");
        Catalog = Require(catalog, "The mapping file has no catalog.");

        var sorted = new SortedDictionary<string, MappedModel>(StringComparer.Ordinal);
        foreach (var model in models)
        {
            Validate(model);
            if (!sorted.TryAdd(model.Model, model))
            {
                throw new MappingFormatException($"The model '{model.Model}' is listed twice.");
            }
        }

        Models = Array.AsReadOnly(sorted.Values.ToArray());
        BaseClasses = Sort(baseClasses, "baseClasses", entry => (entry.From, entry.To));
        Implementations = Sort(implementations, "implementations", entry => (entry.Interface, entry.Class));
        // Sitecore does not tell field types apart by the case of their letters.
        FieldTypes = Sort(fieldTypes, "fieldTypes", entry => (entry.Type, entry.Like), StringComparer.OrdinalIgnoreCase);
        if (FieldTypes.FirstOrDefault(entry => !Converting.FieldTypes.IsKnown(entry.Like)) is { } unknown)
        {
            throw new MappingFormatException(
                $"The list 'fieldTypes' says that '{unknown.Type}' is like '{unknown.Like}', which is no known type. The known types are: {string.Join(", ", Converting.FieldTypes.Known)}.");
        }
    }

    /// <summary>The folder with the code, from the folder of the file.</summary>
    public string Source { get; }

    /// <summary>The template catalog, from the folder of the file.</summary>
    public string Catalog { get; }

    /// <summary>The models, sorted by name.</summary>
    public IReadOnlyList<MappedModel> Models { get; }

    /// <summary>The new base classes that people wrote for old ones, sorted by the old class.</summary>
    public IReadOnlyList<BaseClassMapping> BaseClasses { get; }

    /// <summary>The classes that people chose for interfaces, sorted by the interface.</summary>
    public IReadOnlyList<ChosenClass> Implementations { get; }

    /// <summary>The field types of the project, each with the known type that it behaves like, sorted by type.</summary>
    public IReadOnlyList<FieldTypeAlias> FieldTypes { get; }

    /// <summary>The known type to read a field type as. It is the type itself when the file does not name it.</summary>
    internal string ReadFieldType(string type)
        => FieldTypes.FirstOrDefault(entry => entry.Type.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase))?.Like ?? type;

    /// <summary>Reads a mapping file.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="MappingFormatException">The file is not valid.</exception>
    public static MappingFile Load(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (MappingFormatException exception)
        {
            throw new MappingFormatException($"{path}: {exception.Message}", exception);
        }
    }

    /// <summary>Reads the text of a mapping file.</summary>
    /// <param name="json">The text.</param>
    /// <exception cref="MappingFormatException">The text is not valid.</exception>
    public static MappingFile Parse(string json) => MappingJson.Read(json);

    /// <summary>Writes the file.</summary>
    /// <param name="path">The file.</param>
    public void Save(string path) => File.WriteAllText(path, ToJson());

    /// <summary>The text of the file.</summary>
    public string ToJson() => MappingJson.Write(this);

    /// <summary>Records that a person chose the template of a model.</summary>
    /// <param name="model">The name of the model with its namespace.</param>
    /// <param name="template">The template.</param>
    /// <returns>The new content.</returns>
    public MappingFile Confirm(string model, CatalogTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return With(new MappedModel
        {
            Model = model,
            TemplateId = template.Id,
            Template = template.Path,
            State = MappingState.Confirmed,
        });
    }

    /// <summary>Records that a person decided not to convert a model.</summary>
    /// <param name="model">The name of the model with its namespace.</param>
    /// <returns>The new content.</returns>
    public MappingFile Skip(string model) => With(new MappedModel { Model = model, State = MappingState.Skipped });

    private MappingFile With(MappedModel entry)
        => new(Source, Catalog, Models.Where(model => model.Model != entry.Model).Append(entry), BaseClasses, Implementations, FieldTypes);

    private static IReadOnlyList<T> Sort<T>(
        IEnumerable<T>? entries, string list, Func<T, (string Key, string Value)> read, StringComparer? comparer = null)
    {
        var sorted = new SortedDictionary<string, T>(comparer ?? StringComparer.Ordinal);
        foreach (var entry in entries ?? [])
        {
            var (key, value) = read(entry);
            Require(key, $"The list '{list}' has an incomplete entry.");
            Require(value, $"The list '{list}' has an incomplete entry.");
            if (!sorted.TryAdd(key, entry))
            {
                throw new MappingFormatException($"The list '{list}' has '{key}' twice.");
            }
        }

        return Array.AsReadOnly(sorted.Values.ToArray());
    }

    private static void Validate(MappedModel model)
    {
        Require(model.Model, "The list of models has an entry without a model.");
        var hasTemplate = model.State is MappingState.Matched or MappingState.Confirmed;
        if (hasTemplate && model.TemplateId is null)
        {
            throw new MappingFormatException($"The model '{model.Model}' is {MappingJson.ToText(model.State)}, but has no templateId.");
        }

        if (hasTemplate && string.IsNullOrWhiteSpace(model.Template))
        {
            throw new MappingFormatException($"The model '{model.Model}' is {MappingJson.ToText(model.State)}, but has no template.");
        }
    }

    private static string Require(string? value, string message)
        => string.IsNullOrWhiteSpace(value) ? throw new MappingFormatException(message) : value;
}

/// <summary>The class that a person wrote to take the place of an old base class.</summary>
/// <param name="From">The old base class, with its namespace.</param>
/// <param name="To">The new one, which derives from <c>ExtendedItem</c>, with its namespace.</param>
public sealed record BaseClassMapping(string From, string To);

/// <summary>The class that a person chose for an interface.</summary>
/// <param name="Interface">The interface, with its namespace.</param>
/// <param name="Class">The class to create for it, with its namespace.</param>
public sealed record ChosenClass(string Interface, string Class);

/// <summary>A field type of the project, and the known type that stores its value the same way.</summary>
/// <param name="Type">The field type, as it is in Sitecore.</param>
/// <param name="Like">The known type, for example <c>Treelist</c>.</param>
public sealed record FieldTypeAlias(string Type, string Like);
