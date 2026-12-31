using System.Globalization;
using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Checking;

namespace Axlis.Cli;

/// <summary>Compares the Axlis classes with the catalog. It changes nothing.</summary>
internal static class CheckCommand
{
    private const int SchemaVersion = 1;

    public static (string Text, bool HasErrors) Check(string mappingFile, bool asJson, CancellationToken cancellationToken)
    {
        var mapping = MappingStore.Load(mappingFile);
        var result = ModelChecker.Check(
            MappingStore.FromStoredPath(mapping.Source, mappingFile),
            mapping,
            TemplateCatalog.Load(MappingStore.FromStoredPath(mapping.Catalog, mappingFile)),
            cancellationToken);
        return (asJson ? ToJson(result) : ToText(result), result.HasErrors);
    }

    private static string ToJson(CheckResult result) => JsonText.Write(new { SchemaVersion, result.Classes, result.Findings });

    private static string ToText(CheckResult result)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Axlis classes: {result.Classes}\n");
        foreach (var (level, title) in new[] { (CheckLevel.Error, "Errors"), (CheckLevel.Warning, "Warnings"), (CheckLevel.Information, "Information") })
        {
            var findings = result.Findings.Where(finding => finding.Level == level).ToList();
            if (findings.Count > 0)
            {
                text.AddSection($"{title}: {findings.Count}", findings.Select(finding => string.Create(
                    CultureInfo.InvariantCulture, $"{finding.Location.File}:{finding.Location.Line} {finding.Model}\n    {finding.Text}")));
            }
        }

        if (result.Findings.Count == 0)
        {
            text.Append("\nNo findings.\n");
        }

        return text.ToString();
    }
}
