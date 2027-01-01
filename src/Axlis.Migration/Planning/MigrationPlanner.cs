using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;

namespace Axlis.Migration.Planning;

/// <summary>
/// Puts the models of a mapping file in an order, and counts how far the migration is. Both come from the code on
/// every run, so nothing has to be kept in step.
/// </summary>
public static class MigrationPlanner
{
    /// <summary>The usual number of models in a batch.</summary>
    public const int DefaultBatchSize = 10;

    /// <summary>Makes the plan for all models that are not converted yet.</summary>
    /// <param name="report">The scan. It should have been made with the confirmed models as known models.</param>
    /// <param name="mapping">The mapping file.</param>
    /// <param name="batchSize">The most models in a batch. Only a circle of models can be larger.</param>
    public static MigrationPlan CreatePlan(ScanReport report, MappingFile mapping, int batchSize = DefaultBatchSize)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        var open = GetOpenModels(report, mapping);
        var planned = open.Where(model => model.Entry.State != MappingState.Skipped).ToDictionary(model => model.Scanned.Name, StringComparer.Ordinal);
        var needs = open.ToDictionary(
            model => model.Scanned.Name, model => FindNeededModels(model.Scanned, open), StringComparer.Ordinal);

        TieDerivedClasses(open, needs);

        var batches = DependencyOrder.GetLevels(planned.Keys, name => needs[name].Where(planned.ContainsKey))
            .SelectMany(level => SplitLevel(level, planned, batchSize))
            .Select((names, index) => CreateBatch(index + 1, names, planned, open))
            .ToList();
        return new MigrationPlan
        {
            Batches = batches,
            SkippedDependencies = open
                .Where(model => model.Entry.State == MappingState.Skipped)
                .Select(skipped => new SkippedDependency(
                    skipped.Scanned.Name,
                    planned.Keys.Where(name => needs[name].Contains(skipped.Scanned.Name)).Order(StringComparer.Ordinal).ToList()))
                .Where(skipped => skipped.NeededBy.Count > 0)
                .ToList(),
            Difference = Compare(report, mapping),
        };
    }

    /// <summary>Counts how far the migration is.</summary>
    /// <param name="report">The scan. It should have been made with the confirmed models as known models.</param>
    /// <param name="mapping">The mapping file.</param>
    public static MigrationStatus GetStatus(ScanReport report, MappingFile mapping)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(mapping);

        var difference = Compare(report, mapping);
        var replaced = mapping.BaseClasses.Select(entry => entry.From).ToHashSet(StringComparer.Ordinal);
        var left = GetConverted(report).Concat(difference.Outdated).Concat(difference.GoneDecisions).Concat(replaced)
            .ToHashSet(StringComparer.Ordinal);
        var states = mapping.Models
            .Where(entry => !left.Contains(entry.Model))
            .ToLookup(entry => entry.State);
        return new MigrationStatus
        {
            Converted = report.Models.Count(model => model.IsConverted && model.TemplateId != null),
            Ready = states[MappingState.Matched].Count() + states[MappingState.Confirmed].Count(),
            NeedsPerson = states[MappingState.Suggested].Count() + states[MappingState.Unmatched].Count(),
            Skipped = states[MappingState.Skipped].Count(),
            OldLibraryCalls = report.LibraryCalls.Sum(call => call.Count),
            BridgeReads = report.BridgeReads,
            // A replaced base class still counts here: the old library goes only when the class is gone.
            OldModels = report.Models.Count(model => !model.IsConverted),
            Difference = difference,
        };
    }

    // The entries of the file whose model is in the code and not converted.
    private static List<(MappedModel Entry, ScannedModel Scanned)> GetOpenModels(ScanReport report, MappingFile mapping)
    {
        // A base class that a person replaces by another one is never converted, so nothing waits for it.
        var replaced = mapping.BaseClasses.Select(entry => entry.From).ToHashSet(StringComparer.Ordinal);
        var scanned = report.Models.Where(model => !model.IsConverted && !model.HasConvertedClass && !replaced.Contains(model.Name))
            .ToDictionary(model => model.Name, StringComparer.Ordinal);
        return mapping.Models
            .Where(entry => scanned.ContainsKey(entry.Model))
            .Select(entry => (entry, scanned[entry.Model]))
            .ToList();
    }

    private static HashSet<string> GetConverted(ScanReport report)
        => report.Models.Where(model => model.IsConverted || model.HasConvertedClass).Select(model => model.Name).ToHashSet(StringComparer.Ordinal);

    private static MappingDifference Compare(ScanReport report, MappingFile mapping)
    {
        var entries = mapping.Models.Select(entry => entry.Model).ToHashSet(StringComparer.Ordinal);
        var converted = GetConverted(report);
        var toMap = ModelMapper.GetModelsToMap(report, mapping.Implementations).Select(model => model.Name).ToHashSet(StringComparer.Ordinal);
        return new MappingDifference(
            toMap.Where(name => !entries.Contains(name)).Order(StringComparer.Ordinal).ToList(),
            mapping.Models
                .Where(entry => !entry.IsDecided && !converted.Contains(entry.Model) && !toMap.Contains(entry.Model))
                .Select(entry => entry.Model)
                .ToList(),
            mapping.Models
                .Where(entry => entry.IsDecided && !report.DeclaredTypes.Contains(entry.Model))
                .Select(entry => entry.Model)
                .ToList());
    }

    // Converting a base class alone would leave the properties of the derived classes empty, so it needs them too,
    // and the circle keeps them in one batch. A base class without a template is often the one that all models of a
    // project share. It gets a replacement that a person writes, so it must not tie everything together.
    private static void TieDerivedClasses(List<(MappedModel Entry, ScannedModel Scanned)> open, Dictionary<string, HashSet<string>> needs)
    {
        var bases = open
            .Where(model => !model.Scanned.IsInterface && model.Entry.State is MappingState.Matched or MappingState.Confirmed)
            .Select(model => model.Scanned.Name)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var derived in open.Where(model => !model.Scanned.IsInterface))
        {
            foreach (var name in derived.Scanned.BaseModels.Where(bases.Contains))
            {
                needs[name].Add(derived.Scanned.Name);
            }
        }
    }

    // A converted model should refer only to converted models, so it comes after its bases and property types.
    private static HashSet<string> FindNeededModels(ScannedModel model, List<(MappedModel Entry, ScannedModel Scanned)> open)
    {
        // A property with an interface that the model itself has, such as one that all models share, can be any model.
        // It says nothing about the order.
        var types = model.References
            .Select(reference => reference.Type)
            .Where(type => !model.BaseModels.Contains(type))
            .ToHashSet(StringComparer.Ordinal);
        return open
            .Select(other => other.Scanned)
            .Where(other => other.Name != model.Name
                && (model.BaseModels.Contains(other.Name)
                    || types.Contains(other.Name)
                    || (!other.IsInterface && other.BaseModels.Any(parent => types.Contains(parent) && IsInterface(parent, model)))))
            .Select(other => other.Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static bool IsInterface(string type, ScannedModel model)
        => model.References.Any(reference => reference.Type == type && reference.IsInterface);

    private static IEnumerable<List<string>> SplitLevel(
        List<List<string>> groups, Dictionary<string, (MappedModel Entry, ScannedModel Scanned)> planned, int batchSize)
    {
        var batch = new List<string>();
        foreach (var group in groups
            .OrderBy(group => GetFolder(planned[group[0]].Scanned), StringComparer.Ordinal)
            .ThenBy(group => group[0], StringComparer.Ordinal))
        {
            if (batch.Count > 0 && batch.Count + group.Count > batchSize)
            {
                yield return batch;
                batch = [];
            }

            batch.AddRange(group);
        }

        yield return batch;
    }

    private static string GetFolder(ScannedModel model)
        => model.Location.File.Contains('/') ? model.Location.File[..model.Location.File.LastIndexOf('/')] : string.Empty;

    private static PlanBatch CreateBatch(
        int number,
        List<string> names,
        Dictionary<string, (MappedModel Entry, ScannedModel Scanned)> planned,
        List<(MappedModel Entry, ScannedModel Scanned)> open)
        => new()
        {
            Number = number,
            Models = names.Select(name => planned[name]).Select(model => new PlannedModel
            {
                Model = model.Entry.Model,
                Location = model.Scanned.Location,
                State = model.Entry.State,
                TemplateId = model.Entry.TemplateId,
                Template = model.Entry.Template,
                OwnLogic = model.Scanned.OwnLogic,
            }).ToList(),
            NamedDirectly = open
                .Where(model => !names.Contains(model.Scanned.Name))
                .SelectMany(model => model.Scanned.References
                    .Where(reference => !reference.IsInterface && names.Contains(reference.Type))
                    .Select(reference => new DirectReference(model.Scanned.Name, reference.Property, reference.Type)))
                .ToList(),
            OpenReferences = names
                .SelectMany(name => planned[name].Scanned.References
                    .Where(reference => reference.IsInterface && planned[name].Scanned.BaseModels.Contains(reference.Type)))
                .GroupBy(reference => reference.Type, StringComparer.Ordinal)
                .Where(references => open.Any(model => !model.Scanned.IsInterface
                    && !names.Contains(model.Scanned.Name)
                    && model.Scanned.BaseModels.Contains(references.Key)))
                .OrderBy(references => references.Key, StringComparer.Ordinal)
                .Select(references => new OpenReference(references.Key, references.Count()))
                .ToList(),
        };
}
