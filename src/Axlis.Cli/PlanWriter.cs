using System.Globalization;
using System.Text;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;

namespace Axlis.Cli;

/// <summary>Writes the results of <c>plan</c> and <c>status</c> for people or for other programs.</summary>
internal static class PlanWriter
{
    private const int SchemaVersion = 1;

    public static string ToJson(MigrationPlan plan) => JsonText.Write(new
    {
        SchemaVersion,
        plan.Batches,
        plan.SkippedDependencies,
        plan.Difference.NotInFile,
        plan.Difference.Outdated,
        plan.Difference.GoneDecisions,
    });

    public static string ToJson(MigrationStatus status) => JsonText.Write(new
    {
        SchemaVersion,
        status.Converted,
        status.Total,
        status.Percentage,
        status.Ready,
        status.NeedsPerson,
        status.Skipped,
        status.OldModels,
        status.OldLibraryCalls,
        status.BridgeReads,
        status.CanRemoveOldLibrary,
        status.Difference.NotInFile,
        status.Difference.Outdated,
        status.Difference.GoneDecisions,
    });

    public static string ToText(MigrationPlan plan)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Models to convert: {plan.Batches.Sum(batch => batch.Models.Count)}, in {plan.Batches.Count} batches\n");
        foreach (var batch in plan.Batches)
        {
            text.AddSection($"Batch {batch.Number}{(batch.IsReady ? string.Empty : " (not ready)")}", batch.Models
                .Select(model => $"{model.Model}\n    {model.Location.File}:{model.Location.Line}\n    {model.Template ?? $"needs a template ({Format(model.State)})"}"));
            AddList(text, "Review by hand, own code", batch.Models
                .Where(model => model.OwnLogic.Count > 0)
                .Select(model => $"{model.Model}: {string.Join(", ", model.OwnLogic)}"));
            AddList(text, "Named directly by models outside this batch", batch.NamedDirectly
                .Select(reference => $"{reference.Model}.{reference.Property}: {reference.Type}"));
            AddList(text, "Can hold any model", batch.OpenReferences
                .Select(reference => $"{reference.Type}: {reference.Properties} {(reference.Properties == 1 ? "property" : "properties")}"));
        }

        if (plan.SkippedDependencies.Count > 0)
        {
            text.AddSection("Skipped, but needed", plan.SkippedDependencies
                .Select(skipped => $"{skipped.Model}, by {string.Join(", ", skipped.NeededBy)}"));
        }

        AddDifference(text, plan.Difference);
        return text.ToString();
    }

    public static string ToText(MigrationStatus status)
    {
        var text = new StringBuilder();
        var percentage = status.Percentage is { } value ? $" ({value}%)" : string.Empty;
        AddLine(text, "Converted", $"{status.Converted} of {status.Total}{percentage}");
        AddLine(text, "Ready", status.Ready);
        AddLine(text, "Needs a person", status.NeedsPerson);
        AddLine(text, "Skipped", status.Skipped);
        AddLine(text, "Not in the mapping file", status.Difference.NotInFile.Count);
        AddLine(text, "Models of the old library", status.OldModels);
        AddLine(text, "Calls to the old library", status.OldLibraryCalls);
        AddLine(text, "Calls to GlassBridge.Read", status.BridgeReads);
        if (status.CanRemoveOldLibrary)
        {
            text.Append("\nThe C# files no longer use the old library. Check the views and the configuration before you remove it.\n");
        }

        AddDifference(text, status.Difference);
        return text.ToString();
    }

    private static void AddDifference(StringBuilder text, MappingDifference difference)
    {
        if (difference.NotInFile.Count > 0)
        {
            text.AddSection("Not in the mapping file", difference.NotInFile);
        }

        if (difference.Outdated.Count > 0)
        {
            text.AddSection("In the mapping file, but no longer a model to convert", difference.Outdated);
        }

        if (difference.NotInFile.Count + difference.Outdated.Count > 0)
        {
            text.Append("\nThe mapping file is out of date. Run 'axlis migrate map' again.\n");
        }

        if (difference.GoneDecisions.Count > 0)
        {
            text.AddSection("Confirmed or skipped, but no longer in the code. Rename or delete the entry", difference.GoneDecisions);
        }
    }

    private static void AddList(StringBuilder text, string title, IEnumerable<string> lines)
    {
        var list = lines.ToList();
        if (list.Count > 0)
        {
            text.Append("  ").Append(title).Append(":\n");
            list.ForEach(line => text.Append("    ").Append(line).Append('\n'));
        }
    }

    private static void AddLine(StringBuilder text, string name, object value)
        => text.Append(CultureInfo.InvariantCulture, $"{name + ":",-27}{value}\n");

    private static string Format(MappingState state) => state.ToString().ToLowerInvariant();
}
