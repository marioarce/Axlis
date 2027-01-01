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
        var file = File.Exists(mappingFile) ? MappingFile.Load(mappingFile) : null;
        var previous = file?.Models ?? [];
        var chosenClasses = file?.Implementations.Select(choice => choice.Class) ?? [];
        var report = CodeScanner.ScanFolder(folder, MappingStore.GetConfirmed(previous).Concat(chosenClasses), cancellationToken);
        var result = ModelMapper.Map(report, catalog, previous, file?.Implementations);
        new MappingFile(
            MappingStore.ToStoredPath(folder, mappingFile),
            MappingStore.ToStoredPath(catalogFile, mappingFile),
            result.Models,
            file?.BaseClasses,
            file?.Implementations,
            file?.FieldTypes).Save(mappingFile);
        return asJson ? MapWriter.ToJson(result) : MapWriter.ToText(result, mappingFile);
    }

    /// <summary>Records the template that a person chose for a model.</summary>
    public static string Confirm(string model, string template, string mappingFile, CancellationToken cancellationToken)
    {
        var mapping = MappingStore.Load(mappingFile);
        var chosen = FindTemplate(TemplateCatalog.Load(MappingStore.FromStoredPath(mapping.Catalog, mappingFile)), template);

        // The scan may not count this class as a model. The person says that it is one.
        var report = MappingStore.Scan(mapping, mappingFile, cancellationToken, model);
        RequireModel(report, model);
        mapping.Confirm(model, chosen).Save(mappingFile);
        return $"'{model}' is confirmed for '{chosen.Path}'.\n";
    }

    /// <summary>Records that a model is not to be converted.</summary>
    public static string Skip(string model, string mappingFile, CancellationToken cancellationToken)
    {
        var mapping = MappingStore.Load(mappingFile);
        var report = MappingStore.Scan(mapping, mappingFile, cancellationToken, model);
        RequireModel(report, model);
        mapping.Skip(model).Save(mappingFile);
        return $"'{model}' is skipped.\n";
    }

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
}

/// <summary>A command cannot do its work. The message says why, and what helps.</summary>
internal sealed class CommandException(string message) : Exception(message);
