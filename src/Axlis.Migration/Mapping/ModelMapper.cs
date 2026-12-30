using Axlis.Migration.Catalog;
using Axlis.Migration.Scanning;

namespace Axlis.Migration.Mapping;

/// <summary>Links the models of a scan to the templates of a catalog.</summary>
public static class ModelMapper
{
    /// <summary>
    /// Finds the template of each model. Decisions of people are kept, and everything else is computed again.
    /// </summary>
    /// <param name="report">The scan. It should have been made with the confirmed models as known models.</param>
    /// <param name="catalog">The templates.</param>
    /// <param name="previous">The entries of the last run.</param>
    public static MappingResult Map(ScanReport report, TemplateCatalog catalog, IEnumerable<MappedModel>? previous = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(catalog);

        var converted = report.Models.Where(model => model.IsConverted).Select(model => model.Name).ToHashSet(StringComparer.Ordinal);
        var decided = (previous ?? [])
            .Where(entry => entry.IsDecided && !converted.Contains(entry.Model))
            .ToDictionary(entry => entry.Model, StringComparer.Ordinal);
        var matcher = new TemplateMatcher(catalog);
        var baseModels = report.Models.SelectMany(model => model.BaseModels).ToHashSet(StringComparer.Ordinal);
        var models = GetModelsToMap(report)
            .Where(model => !decided.ContainsKey(model.Name))
            .Select(model => NoteDerivedModels(matcher.Match(model), baseModels))
            .Concat(decided.Values)
            .OrderBy(entry => entry.Model, StringComparer.Ordinal)
            .ToList();

        return new MappingResult
        {
            Models = models,
            Notes = decided.Values
                .OrderBy(entry => entry.Model, StringComparer.Ordinal)
                .SelectMany(entry => CheckDecision(entry, report, catalog))
                .ToList(),
            SharedTemplates = models
                .Where(entry => entry.State is MappingState.Matched or MappingState.Confirmed)
                .GroupBy(entry => entry.TemplateId!.Value)
                .Where(entries => entries.Count() > 1)
                .Select(entries => new SharedTemplate(entries.Key, entries.First().Template!, entries.Select(entry => entry.Model).ToList()))
                .OrderBy(shared => shared.Template, StringComparer.Ordinal)
                .ThenBy(shared => shared.TemplateId.ToString("D"), StringComparer.Ordinal)
                .ToList(),
            PossibleModels = report.Unclear
                .Where(entry => entry.Model != null && !decided.ContainsKey(entry.Model))
                .ToList(),
        };
    }

    /// <summary>The models that need an entry. An interface follows the class that implements it.</summary>
    internal static IEnumerable<ScannedModel> GetModelsToMap(ScanReport report)
    {
        var implemented = report.Models.Where(model => !model.IsInterface).SelectMany(model => model.BaseModels).ToHashSet(StringComparer.Ordinal);
        return report.Models.Where(model => !model.IsConverted && !(model.IsInterface && implemented.Contains(model.Name)));
    }

    private static MappedModel NoteDerivedModels(MappedModel entry, HashSet<string> baseModels)
        => !baseModels.Contains(entry.Model) ? entry : new MappedModel
        {
            Model = entry.Model,
            TemplateId = entry.TemplateId,
            Template = entry.Template,
            State = entry.State,
            Reason = entry.State == MappingState.Matched
                ? $"{entry.Reason} Other models have it as a base, so they are converted in the same batch."
                : $"{entry.Reason} Other models have it as a base, so convert it by hand.",
            Candidates = entry.Candidates,
        };

    private static IEnumerable<string> CheckDecision(MappedModel entry, ScanReport report, TemplateCatalog catalog)
    {
        var state = MappingJson.ToText(entry.State);
        if (!report.DeclaredTypes.Contains(entry.Model))
        {
            yield return $"'{entry.Model}' is {state}, but the folder does not have it any more. It may have a new name.";
        }

        if (entry.TemplateId is { } id && catalog.FindTemplate(id) == null)
        {
            yield return $"'{entry.Model}' is {state} for '{entry.Template}', but the catalog does not have this template any more.";
        }
    }
}

/// <summary>The result of <see cref="ModelMapper"/>. Lists have a fixed order.</summary>
public sealed class MappingResult
{
    /// <summary>The models with their templates, sorted by name.</summary>
    public required IReadOnlyList<MappedModel> Models { get; init; }

    /// <summary>Decisions of people that no longer fit the code or the catalog. They are kept.</summary>
    public required IReadOnlyList<string> Notes { get; init; }

    /// <summary>Templates that more than one model stands for. This is allowed.</summary>
    public required IReadOnlyList<SharedTemplate> SharedTemplates { get; init; }

    /// <summary>Classes that may be models. They have no entry until a person confirms or skips them.</summary>
    public required IReadOnlyList<UnclearCode> PossibleModels { get; init; }
}

/// <summary>A template that more than one model stands for.</summary>
/// <param name="TemplateId">The template ID.</param>
/// <param name="Template">The path of the template.</param>
/// <param name="Models">The names of the models.</param>
public sealed record SharedTemplate(Guid TemplateId, string Template, IReadOnlyList<string> Models);
