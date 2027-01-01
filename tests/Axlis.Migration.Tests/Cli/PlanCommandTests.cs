using System.Text.Json;
using Axlis.Cli;
using Axlis.Migration.Mapping;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Cli;

/// <summary>Tests for <c>axlis migrate plan</c> and <c>axlis migrate status</c>.</summary>
public sealed class PlanCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-plan-").FullName;

    /// <summary>Creates a project with a mapping file.</summary>
    public PlanCommandTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        File.WriteAllText(Path.Combine(_folder, "src", "Models.cs"), """
            using Glass.Mapper.Sc.Configuration.Attributes;
            namespace N
            {
                [SitecoreType] public class Link { public string Format() { return ""; } }
                [SitecoreType] public class Card { public virtual Link Link { get; set; } }
                [SitecoreType] public class New { }
            }
            """);
        new MappingFile("src", "templates.json",
        [
            new() { Model = "N.Link", State = MappingState.Matched, TemplateId = Id(1), Template = "/sitecore/templates/Link" },
            new() { Model = "N.Card", State = MappingState.Suggested },
        ]).Save(MappingPath);
    }

    private string MappingPath => Path.Combine(_folder, "axlis-migration.json");

    /// <summary>The first batch is what to do next. A second run gives the same text and changes no file.</summary>
    [Fact]
    public void Plan_ShowsTheBatches()
    {
        var before = File.ReadAllText(MappingPath);

        var (exitCode, output, error) = Run("migrate", "plan", "--file", MappingPath);

        Assert.Equal((CommandLine.Success, ""), (exitCode, error));
        Assert.Equal(
            """
            Models to convert: 2, in 2 batches

            Batch 1
              N.Link
                Models.cs:4
                /sitecore/templates/Link
              Review by hand, own code:
                N.Link: Format
              Named directly by models outside this batch:
                N.Card.Link: N.Link

            Batch 2 (not ready)
              N.Card
                Models.cs:5
                needs a template (suggested)

            Not in the mapping file
              N.New

            The mapping file is out of date. Run 'axlis migrate map' again.

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            output);
        Assert.Equal(output, Run("migrate", "plan", "--file", MappingPath).Output);
        Assert.Equal(before, File.ReadAllText(MappingPath));
    }

    /// <summary>The status counts each model once.</summary>
    [Fact]
    public void Status_ShowsTheCounts()
    {
        var (exitCode, output, _) = Run("migrate", "status", "--file", MappingPath);

        Assert.Equal(CommandLine.Success, exitCode);
        Assert.StartsWith(
            """
            Converted:                 0 of 3 (0%)
            Ready:                     1
            Needs a person:            1
            Skipped:                   0
            Not in the mapping file:   1
            Models of the old library: 3
            Calls to the old library:  0

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            output,
            StringComparison.Ordinal);
    }

    /// <summary>Programs that read the JSON depend on these names.</summary>
    [Fact]
    public void Json_HasTheDocumentedNames()
    {
        using var plan = JsonDocument.Parse(Run("migrate", "plan", "--file", MappingPath, "--size", "1", "--json").Output);
        using var status = JsonDocument.Parse(Run("migrate", "status", "--file", MappingPath, "--json").Output);

        Assert.Equal(
            ["schemaVersion", "batches", "skippedDependencies", "notInFile", "outdated", "goneDecisions"],
            plan.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            ["number", "isReady", "models", "namedDirectly", "openReferences"],
            plan.RootElement.GetProperty("batches")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            ["schemaVersion", "converted", "total", "percentage", "ready", "needsPerson", "skipped", "oldModels", "oldLibraryCalls", "bridgeReads",
                "canRemoveOldLibrary", "notInFile", "outdated", "goneDecisions"],
            status.RootElement.EnumerateObject().Select(property => property.Name));
    }

    /// <summary>Without a mapping file, the message says what to run.</summary>
    [Theory]
    [InlineData("plan")]
    [InlineData("status")]
    public void AMissingMappingFileIsNamed(string command)
    {
        var (exitCode, output, error) = Run("migrate", command, "--file", Path.Combine(_folder, "missing.json"));

        Assert.Equal((CommandLine.Failed, ""), (exitCode, output));
        Assert.Contains("Run 'axlis migrate map' first", error, StringComparison.Ordinal);
    }

    /// <summary>Wrong arguments are named, not ignored.</summary>
    [Theory]
    [InlineData("plan src", "takes no folder")]
    [InlineData("plan --size 0", "needs a number above 0")]
    [InlineData("plan --size ten", "needs a number above 0")]
    [InlineData("status --size 1", "Unknown option '--size'")]
    public void Arguments_AreChecked(string args, string message)
    {
        var (exitCode, _, error) = Run(["migrate", .. args.Split(' ')]);

        Assert.Equal(CommandLine.InvalidArguments, exitCode);
        Assert.Contains(message, error, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = CommandLine.Run(args, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }
}
