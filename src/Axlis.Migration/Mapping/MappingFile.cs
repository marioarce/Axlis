using Axlis.Migration.Catalog;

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
    /// <exception cref="MappingFormatException">A value is missing, or a model is listed twice.</exception>
    public MappingFile(string source, string catalog, IEnumerable<MappedModel> models)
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
    }

    /// <summary>The folder with the code, from the folder of the file.</summary>
    public string Source { get; }

    /// <summary>The template catalog, from the folder of the file.</summary>
    public string Catalog { get; }

    /// <summary>The models, sorted by name.</summary>
    public IReadOnlyList<MappedModel> Models { get; }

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
        => new(Source, Catalog, Models.Where(model => model.Model != entry.Model).Append(entry));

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
