using System.Globalization;
using System.Text;
using Axlis.Migration.Scanning;

namespace Axlis.Cli;

/// <summary>Writes a scan report for people or for other programs.</summary>
internal static class ReportWriter
{
    private const int SchemaVersion = 1;

    public static string ToJson(ScanReport report) => JsonText.Write(new
    {
        SchemaVersion,
        report.Files,
        report.Views,
        report.Models,
        report.PropertyTypes,
        report.LibraryCalls,
        report.Unclear,
    });

    public static string ToText(ScanReport report)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"C# files: {report.Files}\nRazor views: {report.Views}\n");

        var withLogic = report.Models.Where(model => model.OwnLogic.Count > 0).ToList();
        text.AddSection( "Models", report.Models
            .GroupBy(model => model.Library)
            .OrderBy(models => models.Key)
            .Select(models => $"{models.Key}: {models.Count(model => !model.IsInterface)} classes, {models.Count(model => model.IsInterface)} interfaces"));
        text.AddSection( "Property types", report.PropertyTypes
            .Select(entry => $"{entry.Library,-9}  {entry.Count,5}  {entry.Type}{(entry.Resolved ? string.Empty : "  (type not found)")}"));
        text.AddSection( $"Models with their own logic: {withLogic.Count}", withLogic
            .Select(model => $"{Format(model.Location)}  {model.Name}: {string.Join(", ", model.OwnLogic)}"));
        text.AddSection( "Calls to the old library", report.LibraryCalls
            .Select(entry => $"{entry.Library,-9}  {entry.Count,5}  {entry.Method}"));
        text.AddSection( $"Unclear, please check: {report.Unclear.Count}", report.Unclear
            .Select(entry => $"{Format(entry.Location)}  {entry.Reason}"));
        return text.ToString();
    }

    private static string Format(CodeLocation location) => $"{location.File}:{location.Line}";
}
