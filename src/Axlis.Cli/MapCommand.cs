using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;

namespace Axlis.Cli;

/// <summary>Links models to templates. It writes the mapping file and nothing else.</summary>
internal static class MapCommand
{
    /// <summary>Finds the template of each model and updates the mapping file.</summary>
    public static string Map(string folder, string catalogFile, string mappingFile, bool asJson, CancellationToken cancellationToken)
    {
        var catalog = TemplateCatalog.Load(catalogFile);
        var previous = File.Exists(mappingFile) ? MappingFile.Load(mappingFile).Models : [];
        var report = CodeScanner.ScanFolder(folder, GetConfirmed(previous), cancellationToken);
        var result = ModelMapper.Map(report, catalog, previous);
        new MappingFile(ToStoredPath(folder, mappingFile), ToStoredPath(catalogFile, mappingFile), result.Models).Save(mappingFile);
        return asJson ? MapWriter.ToJson(result) : MapWriter.ToText(result, mappingFile);
    }

    /// <summary>Records the template that a person chose for a model.</summary>
    public static string Confirm(string model, string template, string mappingFile, CancellationToken cancellationToken)
    {
        var mapping = Load(mappingFile);
        var chosen = FindTemplate(TemplateCatalog.Load(FromStoredPath(mapping.Catalog, mappingFile)), template);

        // The scan may not count this class as a model. The person says that it is one.
        var report = CodeScanner.ScanFolder(
            FromStoredPath(mapping.Source, mappingFile), GetConfirmed(mapping.Models).Append(model), cancellationToken);
        RequireModel(report, model);
        mapping.Confirm(model, chosen).Save(mappingFile);
        return $"'{model}' is confirmed for '{chosen.Path}'.\n";
    }

    /// <summary>Records that a model is not to be converted.</summary>
    public static string Skip(string model, string mappingFile, CancellationToken cancellationToken)
    {
        var mapping = Load(mappingFile);
        var report = CodeScanner.ScanFolder(FromStoredPath(mapping.Source, mappingFile), [model], cancellationToken);
        RequireModel(report, model);
        mapping.Skip(model).Save(mappingFile);
        return $"'{model}' is skipped.\n";
    }

    private static MappingFile Load(string mappingFile)
        => File.Exists(mappingFile)
            ? MappingFile.Load(mappingFile)
            : throw new CommandException($"The mapping file '{mappingFile}' does not exist. Run 'axlis migrate map' first.");

    private static IEnumerable<string> GetConfirmed(IEnumerable<MappedModel> models)
        => models.Where(model => model.State == MappingState.Confirmed).Select(model => model.Model);

    private static void RequireModel(ScanReport report, string model)
    {
        var found = report.Models.FirstOrDefault(candidate => candidate.Name == model)
            ?? throw new CommandException($"The folder has no class or interface '{model}'. Write its name with the namespace.");
        if (found.IsConverted)
        {
            throw new CommandException($"'{model}' is already an Axlis class.");
        }
    }

    private static CatalogTemplate FindTemplate(TemplateCatalog catalog, string text)
    {
        if (Guid.TryParse(text, out var id))
        {
            return catalog.FindTemplate(id) ?? throw new CommandException($"The catalog has no template with the ID '{text}'.");
        }

        var found = catalog.Templates.Where(template => template.Path.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new CommandException($"The catalog has no template '{text}'. Write its ID or its full path."),
            _ => throw new CommandException($"The catalog has {found.Count} templates '{text}'. Write the ID."),
        };
    }

    // The file is in source control, so its paths have to work on every computer.
    private static string ToStoredPath(string path, string mappingFile)
        => Path.GetRelativePath(GetFolder(mappingFile), Path.GetFullPath(path)).Replace('\\', '/');

    private static string FromStoredPath(string path, string mappingFile) => Path.GetFullPath(path, GetFolder(mappingFile));

    private static string GetFolder(string mappingFile) => Path.GetDirectoryName(Path.GetFullPath(mappingFile))!;
}

/// <summary>A command cannot do its work. The message says why, and what helps.</summary>
internal sealed class CommandException(string message) : Exception(message);
