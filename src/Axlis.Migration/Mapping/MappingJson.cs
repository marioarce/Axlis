using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axlis.Migration.Mapping;

/// <summary>Reads and writes the text of a mapping file.</summary>
internal static class MappingJson
{
    private const int Version = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,

        // Keeps names such as "List<Banner>" readable. The file is never placed inside HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ToText(MappingState state) => JsonNamingPolicy.CamelCase.ConvertName(state.ToString());

    public static string Write(MappingFile file)
    {
        var json = JsonSerializer.Serialize(
            new FileContent
            {
                Version = Version,
                Source = file.Source,
                Catalog = file.Catalog,
                Models = file.Models.Select(model => new ModelContent
                {
                    Model = model.Model,
                    TemplateId = model.TemplateId?.ToString("D"),
                    Template = model.Template,
                    State = ToText(model.State),
                    Reason = model.Reason,
                    Candidates = model.Candidates.Count == 0 ? null : model.Candidates.Select(candidate => new CandidateContent
                    {
                        TemplateId = candidate.TemplateId.ToString("D"),
                        Template = candidate.Template,
                        Fields = candidate.Fields,
                        Properties = candidate.Properties,
                    }).ToList(),
                }).ToList(),
                BaseClasses = file.BaseClasses.Count == 0 ? null : file.BaseClasses,
                Implementations = file.Implementations.Count == 0 ? null : file.Implementations,
                FieldTypes = file.FieldTypes.Count == 0 ? null : file.FieldTypes,
            },
            Options);
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    public static MappingFile Read(string json)
    {
        try
        {
            // The version comes first: a newer file can have properties that this version does not know.
            RequireKnownVersion(json);
            var file = JsonSerializer.Deserialize<FileContent>(json, Options)!;
            var models = file.Models ?? throw new MappingFormatException("The mapping file has no list of models.");
            return new MappingFile(file.Source!, file.Catalog!, models.Select(ToModel), RequireEntries(file.BaseClasses), RequireEntries(file.Implementations),
                RequireEntries(file.FieldTypes));
        }
        catch (JsonException exception)
        {
            throw new MappingFormatException($"The mapping file is not valid. {exception.Message}", exception);
        }
    }

    private static IEnumerable<T>? RequireEntries<T>(IReadOnlyList<T?>? entries) where T : class
        => entries?.Select(entry => entry ?? throw new MappingFormatException("The mapping file has an empty entry."));

    private static MappedModel ToModel(ModelContent? model)
    {
        if (string.IsNullOrWhiteSpace(model?.Model))
        {
            throw new MappingFormatException("The list of models has an entry without a model.");
        }

        var state = Enum.GetValues<MappingState>().Where(value => ToText(value) == model.State).ToList();
        if (state.Count == 0)
        {
            throw new MappingFormatException($"The model '{model.Model}' has the state '{model.State}', which does not exist.");
        }

        return new MappedModel
        {
            Model = model.Model,
            TemplateId = model.TemplateId == null ? null : ToId(model.TemplateId, model.Model),
            Template = model.Template,
            State = state[0],
            Reason = model.Reason,
            Candidates = (model.Candidates ?? []).Select(candidate => ToCandidate(candidate, model.Model)).ToList(),
        };
    }

    private static TemplateCandidate ToCandidate(CandidateContent? candidate, string model)
        => string.IsNullOrWhiteSpace(candidate?.Template)
            ? throw new MappingFormatException($"The model '{model}' has a candidate without a template.")
            : new TemplateCandidate(ToId(candidate.TemplateId, model), candidate.Template, candidate.Fields, candidate.Properties);

    private static Guid ToId(string? text, string model)
        => Guid.TryParse(text, CultureInfo.InvariantCulture, out var id) && id != Guid.Empty
            ? id
            : throw new MappingFormatException($"The model '{model}' has the templateId '{text}', which is not a valid ID.");

    private static void RequireKnownVersion(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("version", out var version))
        {
            throw new MappingFormatException("The mapping file has no version.");
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != Version)
        {
            throw new MappingFormatException(
                $"The mapping file has version {version.GetRawText()}. This version of Axlis.Migration reads version {Version}.");
        }
    }

    private sealed class FileContent
    {
        public int Version { get; init; }

        public string? Source { get; init; }

        public string? Catalog { get; init; }

        public IReadOnlyList<ModelContent?>? Models { get; init; }

        public IReadOnlyList<BaseClassMapping?>? BaseClasses { get; init; }

        public IReadOnlyList<ChosenClass?>? Implementations { get; init; }

        public IReadOnlyList<FieldTypeAlias?>? FieldTypes { get; init; }
    }

    private sealed class ModelContent
    {
        public string? Model { get; init; }

        public string? TemplateId { get; init; }

        public string? Template { get; init; }

        public string? State { get; init; }

        public string? Reason { get; init; }

        public IReadOnlyList<CandidateContent?>? Candidates { get; init; }
    }

    private sealed class CandidateContent
    {
        public string? TemplateId { get; init; }

        public string? Template { get; init; }

        public int Fields { get; init; }

        public int Properties { get; init; }
    }
}
