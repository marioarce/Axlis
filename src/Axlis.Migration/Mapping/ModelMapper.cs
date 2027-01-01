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
    /// <param name="implementations">The classes that people chose for interfaces.</param>
    public static MappingResult Map(
        ScanReport report,
        TemplateCatalog catalog,
        IEnumerable<MappedModel>? previous = null,
        IEnumerable<ChosenClass>? implementations = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(catalog);

        var converted = report.Models.Where(model => model.IsConverted || model.HasConvertedClass)
            .Select(model => model.Name)
            .ToHashSet(StringComparer.Ordinal);
        var decided = MoveToClasses(previous ?? [], report)
            .Where(entry => entry.IsDecided && !converted.Contains(entry.Model))
            .ToDictionary(entry => entry.Model, StringComparer.Ordinal);
        var matcher = new TemplateMatcher(catalog);
        var baseModels = report.Models.SelectMany(model => model.BaseModels).ToHashSet(StringComparer.Ordinal);
        var models = GetModelsToMap(report, implementations)
            .Where(model => !decided.ContainsKey(model.Name))
            .Select(model => NoteClasses(NoteDerivedModels(matcher.Match(model), baseModels), model))
            .Concat(decided.Values)
            .OrderBy(entry => entry.Model, StringComparer.Ordinal)
            .ToList();

        return new MappingResult
        {
            Models = models,
            BaseInterfaces = GetBaseInterfaces(report).Count(name => !decided.ContainsKey(name)),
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

    /// <summary>
    /// The models that need an entry. An interface follows the class that implements it, and one that is only a base
    /// of other interfaces needs no class.
    /// </summary>
    internal static IEnumerable<ScannedModel> GetModelsToMap(ScanReport report, IEnumerable<ChosenClass>? implementations = null)
    {
        var implemented = GetImplemented(report);
        var bases = GetBaseInterfaces(report).ToHashSet(StringComparer.Ordinal);
        // A chosen class that is not there yet is still to be written, also when other classes have the interface.
        var chosen = (implementations ?? [])
            .Where(choice => !report.DeclaredTypes.Contains(choice.Class))
            .Select(choice => choice.Interface)
            .ToHashSet(StringComparer.Ordinal);
        return report.Models.Where(model => !model.IsConverted
            && (chosen.Contains(model.Name) && !model.HasConvertedClass
                || !(model.IsInterface && implemented.Contains(model.Name)) && !bases.Contains(model.Name)));
    }

    private static HashSet<string> GetImplemented(ScanReport report)
        => report.Models.Where(model => !model.IsInterface).SelectMany(model => model.BaseModels).ToHashSet(StringComparer.Ordinal);

    // Interfaces without a class that nothing returns or asks for, and that other interfaces derive from.
    private static IEnumerable<string> GetBaseInterfaces(ScanReport report)
    {
        var implemented = GetImplemented(report);
        var bases = report.Models.SelectMany(model => model.BaseModels).ToHashSet(StringComparer.Ordinal);
        var returned = report.Models.SelectMany(model => model.References).Select(reference => reference.Type).ToHashSet(StringComparer.Ordinal);
        return report.Models
            .Where(model => model is { IsInterface: true, IsConverted: false, IsAskedFor: false }
                && bases.Contains(model.Name) && !implemented.Contains(model.Name) && !returned.Contains(model.Name))
            .Select(model => model.Name);
    }

    // A decision about an interface, from a run that did not know its class, is a decision about that class.
    private static IEnumerable<MappedModel> MoveToClasses(IEnumerable<MappedModel> previous, ScanReport report)
    {
        var entries = previous.ToList();
        var decided = entries.Where(entry => entry.IsDecided).ToDictionary(entry => entry.Model, StringComparer.Ordinal);
        foreach (var model in report.Models.Where(model => model.ClassOf != null))
        {
            if (!decided.ContainsKey(model.Name) && decided.TryGetValue(model.ClassOf!, out var entry))
            {
                entries.RemoveAll(other => other.Model == model.ClassOf || other.Model == model.Name);
                entries.Add(new MappedModel
                {
                    Model = model.Name,
                    TemplateId = entry.TemplateId,
                    Template = entry.Template,
                    State = entry.State,
                });
            }
        }

        return entries;
    }

    private static MappedModel NoteClasses(MappedModel entry, ScannedModel model)
    {
        var note = model.ClassOf != null ? $"It is the class of '{model.ClassOf}'."
            : model.SeveralClasses.Count > 0
                ? $"Several classes implement it: {string.Join(", ", model.SeveralClasses)}. Name one in 'implementations'."
                : null;
        return note == null ? entry : new MappedModel
        {
            Model = entry.Model,
            TemplateId = entry.TemplateId,
            Template = entry.Template,
            State = entry.State,
            Reason = $"{entry.Reason} {note}",
            Candidates = entry.Candidates,
        };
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

    /// <summary>
    /// The number of interfaces without an entry because they are only a base of other interfaces.
    /// </summary>
    public int BaseInterfaces { get; init; }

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
