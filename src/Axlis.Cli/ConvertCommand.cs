using System.Globalization;
using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Planning;

namespace Axlis.Cli;

/// <summary>Rewrites Glass Mapper classes. It shows the changes, and writes them only when asked to.</summary>
internal static class ConvertCommand
{
    private const int SchemaVersion = 1;

    private const string Package = "Axlis.ORM.Bridge.GlassMapper.Sitecore102";

    private const string CheckPage = "https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.ORM.Bridge.GlassMapper.Samples";

    private const string NextStep = "As long as the site has Glass Mapper, install " + Package
        + " for the converted classes. Run its check page on your site first: " + CheckPage;

    public static string Convert(
        IReadOnlyList<string> models, string mappingFile, bool apply, bool asJson, CancellationToken cancellationToken)
    {
        var mapping = MappingStore.Load(mappingFile);
        var folder = MappingStore.FromStoredPath(mapping.Source, mappingFile);
        var catalog = TemplateCatalog.Load(MappingStore.FromStoredPath(mapping.Catalog, mappingFile));
        if (models.Count == 0)
        {
            var report = MappingStore.Scan(mapping, mappingFile, cancellationToken);
            var plan = MigrationPlanner.CreatePlan(report, mapping);
            // When nothing is left to convert, the converted classes that still ask Glass Mapper are looked at again.
            models = plan.Batches.Count > 0
                ? plan.Batches[0].Models.Select(model => model.Model).ToList()
                : report.Models.Where(model => model is { IsConverted: true, ReadsThroughBridge: true }).Select(model => model.Name).ToList();
        }

        var result = ModelConverter.Convert(folder, mapping, catalog, models, cancellationToken);
        if (apply)
        {
            result.Save(folder);
        }

        return asJson ? ToJson(result, apply) : ToText(result, apply);
    }

    private static string ToJson(ConversionResult result, bool applied) => JsonText.Write(new
    {
        SchemaVersion,
        Applied = applied,
        result.Models,
        Files = result.Files.Select(file => new { file.File, Diff = file.GetDiff() }),
        result.UnknownFieldTypes,
        Package,
        CheckPage,
    });

    private static string ToText(ConversionResult result, bool applied)
    {
        var text = new StringBuilder();
        if (result.Models.Count == 0)
        {
            return "There is nothing to convert: the plan is empty.\n";
        }

        AddModels(text, result, ConversionState.Converted, applied ? "Converted" : "To convert");
        AddModels(text, result, ConversionState.Blocked, "Blocked, not changed");
        AddModels(text, result, ConversionState.Skipped, "Skipped");
        if (result.UnknownFieldTypes.Count > 0)
        {
            text.AddSection(
                $"Field types that Axlis.ORM does not know: {result.UnknownFieldTypes.Count}",
                result.UnknownFieldTypes
                    .Select(type => string.Create(CultureInfo.InvariantCulture, $"{type.Type}: {type.Fields} {(type.Fields == 1 ? "field" : "fields")}"))
                    .Append("Name the known type that each behaves like in 'fieldTypes' of the mapping file."));
        }

        foreach (var file in result.Files)
        {
            text.Append('\n').Append(file.GetDiff());
        }

        if (result.Files.Count > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n{(applied ? "Written" : "Nothing is written. Add --apply to write")}: {result.Files.Count} {(result.Files.Count == 1 ? "file" : "files")}.\n");
            text.Append('\n').Append(NextStep).Append('\n');
        }

        return text.ToString();
    }

    private static void AddModels(StringBuilder text, ConversionResult result, ConversionState state, string title)
    {
        var models = result.Models.Where(model => model.State == state).ToList();
        if (models.Count > 0)
        {
            text.AddSection($"{title}: {models.Count}", models.Select(model => string.Concat(
                model.Reasons.Concat(model.Notes)
                    .Select(note => note.Location.File.Length == 0
                        ? $"\n    {note.Text}"
                        : string.Create(CultureInfo.InvariantCulture, $"\n    {note.Location.File}:{note.Location.Line} {note.Text}"))
                    .Prepend(model.Model))));
        }
    }
}
