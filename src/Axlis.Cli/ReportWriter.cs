using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axlis.Migration.Scanning;

namespace Axlis.Cli;

/// <summary>Writes a scan report for people or for other programs.</summary>
internal static class ReportWriter
{
    private const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },

        // Keeps names such as "List<Banner>" readable. The output is never placed inside HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ToJson(ScanReport report)
    {
        var json = JsonSerializer.Serialize(
            new
            {
                SchemaVersion,
                report.Files,
                report.Views,
                report.Models,
                report.PropertyTypes,
                report.LibraryCalls,
                report.Unclear,
            },
            JsonOptions);
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    public static string ToText(ScanReport report)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"C# files: {report.Files}\nRazor views: {report.Views}\n");

        var withLogic = report.Models.Where(model => model.OwnLogic.Count > 0).ToList();
        AddSection(text, "Models", report.Models
            .GroupBy(model => model.Library)
            .OrderBy(models => models.Key)
            .Select(models => $"{models.Key}: {models.Count(model => !model.IsInterface)} classes, {models.Count(model => model.IsInterface)} interfaces"));
        AddSection(text, "Property types", report.PropertyTypes
            .Select(entry => $"{entry.Library,-9}  {entry.Count,5}  {entry.Type}{(entry.Resolved ? string.Empty : "  (type not found)")}"));
        AddSection(text, $"Models with their own logic: {withLogic.Count}", withLogic
            .Select(model => $"{Format(model.Location)}  {model.Name}: {string.Join(", ", model.OwnLogic)}"));
        AddSection(text, "Calls to the old library", report.LibraryCalls
            .Select(entry => $"{entry.Library,-9}  {entry.Count,5}  {entry.Method}"));
        AddSection(text, $"Unclear, please check: {report.Unclear.Count}", report.Unclear
            .Select(entry => $"{Format(entry.Location)}  {entry.Reason}"));
        return text.ToString();
    }

    private static void AddSection(StringBuilder text, string title, IEnumerable<string> lines)
    {
        text.Append('\n').Append(title).Append('\n');
        foreach (var line in lines.DefaultIfEmpty("none"))
        {
            text.Append("  ").Append(line).Append('\n');
        }
    }

    private static string Format(CodeLocation location) => $"{location.File}:{location.Line}";
}
