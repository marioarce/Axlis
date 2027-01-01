using System.Globalization;
using System.Text;
using Axlis.Migration.Mapping;

namespace Axlis.Cli;

/// <summary>Writes the result of <c>map</c> for people or for other programs.</summary>
internal static class MapWriter
{
    private const int SchemaVersion = 1;

    public static string ToJson(MappingResult result) => JsonText.Write(new
    {
        SchemaVersion,
        Models = result.Models.Select(model => new
        {
            model.Model,
            model.TemplateId,
            model.Template,
            model.State,
            model.Reason,
            Candidates = model.Candidates.Count == 0 ? null : model.Candidates,
        }),
        result.PossibleModels,
        result.SharedTemplates,
        result.Notes,
        result.BaseInterfaces,
    });

    public static string ToText(MappingResult result, string mappingFile)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Mapping file: {mappingFile}\n");
        text.AddSection("Models", Enum.GetValues<MappingState>()
            .Select(state => $"{state.ToString().ToLowerInvariant(),-9}  {result.Models.Count(model => model.State == state),5}"));

        if (result.BaseInterfaces > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\nLeft out, as they are only a base of other interfaces: {result.BaseInterfaces}\n");
        }

        var open = result.Models.Where(model => model.State is MappingState.Suggested or MappingState.Unmatched).ToList();
        text.AddSection($"Needs a template: {open.Count}", open.SelectMany(Describe));
        text.AddSection($"May be a model: {result.PossibleModels.Count}", result.PossibleModels
            .Select(entry => $"{entry.Model}\n    {entry.Location.File}:{entry.Location.Line}  {entry.Reason}"));
        text.AddSection($"Templates with more than one model: {result.SharedTemplates.Count}", result.SharedTemplates
            .Select(shared => $"{shared.Template}: {string.Join(", ", shared.Models)}"));
        text.AddSection($"Decisions to check: {result.Notes.Count}", result.Notes);

        if (open.Count + result.PossibleModels.Count > 0)
        {
            text.Append("""

                To settle a model:
                  axlis migrate map confirm <model> <template ID or path>
                  axlis migrate map skip <model>

                """.Replace("\r\n", "\n", StringComparison.Ordinal));
        }

        return text.ToString();
    }

    private static IEnumerable<string> Describe(MappedModel model)
    {
        yield return model.Model;
        yield return $"  {model.Reason}";
        foreach (var candidate in model.Candidates)
        {
            yield return $"  {candidate.Fields} of {candidate.Properties}  {candidate.Template}  {candidate.TemplateId:D}";
        }
    }
}
