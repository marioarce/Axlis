using System.Text.Json;
using Axlis.Cli;

namespace Axlis.Migration.Tests.Cli;

/// <summary>Tests for the arguments, the output and the exit codes of the <c>axlis</c> command.</summary>
public sealed class CommandLineTests
{
    private static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "Scanning", "Sample");

    /// <summary>The sample has unclear code. The scan is still complete.</summary>
    [Fact]
    public void Scan_EndsNormallyWithUnclearCode()
    {
        var (exitCode, output, error) = Run("migrate", "scan", Sample);

        Assert.Equal(CommandLine.Success, exitCode);
        Assert.Contains("C# files: 10\nRazor views: 7\n", output, StringComparison.Ordinal);
        Assert.Contains("  Glass: 7 classes, 3 interfaces\n", output, StringComparison.Ordinal);
        Assert.Contains("Glass          1  ExternalValue  (type not found)\n", output, StringComparison.Ordinal);
        Assert.Contains("Unclear, please check: 8\n", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    /// <summary>Programs that read the JSON depend on these names.</summary>
    [Fact]
    public void Scan_WritesTheDocumentedJson()
    {
        var (exitCode, output, _) = Run("migrate", "scan", "--json", Sample);

        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        Assert.Equal(CommandLine.Success, exitCode);
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(10, root.GetProperty("files").GetInt32());
        Assert.Equal(7, root.GetProperty("views").GetInt32());
        Assert.Equal("""{"library":"glass","type":"string","count":8,"resolved":true}""", Compact(root.GetProperty("propertyTypes")[0]));
        Assert.Equal("""{"library":"glass","method":"IMvcContext.GetDataSourceItem","count":2}""", Compact(root.GetProperty("libraryCalls")[0]));
        Assert.Equal(
            """{"name":"SampleSite.Models.Articles.Article","library":"synthesis","isInterface":false,"location":{"file":"Models/Article.Custom.cs","line":3},"isConverted":false,"templateId":"{22222222-2222-2222-2222-222222222222}","baseModels":["SampleSite.Models.Articles.IArticleItem"],"hasUnknownBase":false,"fields":[{"property":"Heading"}],"references":[],"ownLogic":["ShortHeading"]}""",
            Compact(root.GetProperty("models")[0]));
        Assert.Equal(
            """{"location":{"file":"Site/Broken.cs","line":7},"reason":"The file has a syntax error, so parts of it may be missing from the counts."}""",
            Compact(root.GetProperty("unclear")[1]));
    }

    /// <summary>A failed run has its own exit code, and writes nothing that looks like a result.</summary>
    [Fact]
    public void Scan_FailsForAMissingFolder()
    {
        var (exitCode, output, error) = Run("migrate", "scan", Path.Combine(Sample, "missing"));

        Assert.Equal(CommandLine.Failed, exitCode);
        Assert.Empty(output);
        Assert.Contains("does not exist", error, StringComparison.Ordinal);
    }

    /// <summary>Wrong arguments are named, not ignored.</summary>
    [Theory]
    [InlineData("", "No command")]
    [InlineData("migrate convert x", "Unknown command 'migrate convert x'")]
    [InlineData("migrate scan", "needs one folder")]
    [InlineData("migrate scan a b", "needs one folder")]
    [InlineData("migrate scan a --jsn", "Unknown option '--jsn'")]
    public void Run_RejectsInvalidArguments(string args, string expected)
    {
        var (exitCode, output, error) = Run(args.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(CommandLine.InvalidArguments, exitCode);
        Assert.Empty(output);
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    /// <summary>A script with an empty variable passes a blank folder.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Scan_RejectsABlankFolder(string folder)
    {
        var (exitCode, _, error) = Run("migrate", "scan", folder);

        Assert.Equal(CommandLine.InvalidArguments, exitCode);
        Assert.Contains("needs one folder", error, StringComparison.Ordinal);
    }

    /// <summary>The help shows the usage of the command.</summary>
    [Theory]
    [InlineData("--help")]
    [InlineData("migrate", "scan", "-h")]
    public void Help_ShowsTheUsage(params string[] args)
    {
        var (exitCode, output, _) = Run(args);

        Assert.Equal(CommandLine.Success, exitCode);
        Assert.Contains("axlis migrate scan <folder> [--json]", output, StringComparison.Ordinal);
    }

    private static string Compact(JsonElement element) => JsonSerializer.Serialize(element);

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = CommandLine.Run(args, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }
}
