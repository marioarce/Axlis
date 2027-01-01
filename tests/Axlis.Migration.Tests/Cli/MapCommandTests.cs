using System.Text.Json;
using Axlis.Cli;
using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Cli;

/// <summary>Tests for <c>axlis migrate map</c>, from the arguments to the mapping file.</summary>
public sealed class MapCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-map-").FullName;

    /// <summary>Creates a project with one model for each result.</summary>
    public MapCommandTests()
    {
        Write("src/Models.cs", """
            using Glass.Mapper.Sc.Configuration.Attributes;
            namespace N
            {
                [SitecoreType] public class Banner { public virtual string Title { get; set; } }
                [SitecoreType] public class Promo { public virtual string Title { get; set; } }
                [SitecoreType] public class Footer { public virtual string Copyright { get; set; } }
                public class Hero { public virtual string Title { get; set; } }
                public class Teaser : Axlis.ORM.Core.ExtendedItem { }
            }
            """);
        Write("src/Hero.cshtml", "@model N.Hero");
        SaveCatalog(Template(1, "Banner", null, Field(10, "Title")), Template(2, "Other", null, Field(20, "Text")));
    }

    private string MappingPath => Path.Combine(_folder, "axlis-migration.json");

    private string CatalogPath => Path.Combine(_folder, "data", "templates.json");

    /// <summary>The paths in the file start at its folder, so the file works on every computer.</summary>
    [Fact]
    public void Map_WritesTheFileAndASummary()
    {
        var (exitCode, output, error) = Map();

        var file = MappingFile.Load(MappingPath);
        Assert.Equal((CommandLine.Success, ""), (exitCode, error));
        Assert.Equal(("src", "data/templates.json"), (file.Source, file.Catalog));
        Assert.Equal(
            [("N.Banner", MappingState.Matched), ("N.Footer", MappingState.Unmatched), ("N.Promo", MappingState.Suggested)],
            file.Models.Select(model => (model.Model, model.State)));
        Assert.Contains("  matched        1\n  suggested      1\n  unmatched      1\n  confirmed      0\n", output, StringComparison.Ordinal);
        Assert.Contains("    1 of 1  /sitecore/templates/Project/Sample/Banner  00000000-0000-0000-0000-000000000001\n", output, StringComparison.Ordinal);
        Assert.Contains("May be a model: 1\n  N.Hero\n    Hero.cshtml:1  'Hero' is the model of a view", output, StringComparison.Ordinal);
    }

    /// <summary>A second run without news does not change one byte.</summary>
    [Fact]
    public void Map_WritesTheSameFileAgain()
    {
        Map();
        var first = File.ReadAllBytes(MappingPath);

        Map();

        Assert.Equal(first, File.ReadAllBytes(MappingPath));
    }

    /// <summary>Programs that read the JSON depend on these names.</summary>
    [Fact]
    public void Map_WritesTheDocumentedJson()
    {
        var (_, output, _) = Map("--json");

        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        Assert.Equal(["schemaVersion", "models", "possibleModels", "sharedTemplates", "notes", "baseInterfaces"], root.EnumerateObject().Select(property => property.Name));
        Assert.Equal("suggested", root.GetProperty("models")[2].GetProperty("state").GetString());
        Assert.Equal(1, root.GetProperty("models")[2].GetProperty("candidates")[0].GetProperty("fields").GetInt32());
        Assert.Equal("N.Hero", root.GetProperty("possibleModels")[0].GetProperty("model").GetString());
    }

    /// <summary>A decision survives a run with another catalog. The ID and the path of a template both work.</summary>
    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000002")]
    [InlineData("/Sitecore/Templates/Project/Sample/Other")]
    public void Confirm_IsKeptWithAChangedCatalog(string template)
    {
        Map();

        var (exitCode, output, _) = Run("migrate", "map", "confirm", "N.Promo", template, "--file", MappingPath);
        SaveCatalog(Template(3, "Promo", null, Field(30, "Title")));
        var (_, summary, _) = Map();

        Assert.Equal(CommandLine.Success, exitCode);
        Assert.Equal("'N.Promo' is confirmed for '/sitecore/templates/Project/Sample/Other'.\n", output);
        Assert.Equal((MappingState.Confirmed, (Guid?)Id(2)), GetEntry("N.Promo"));
        Assert.Contains("Decisions to check: 1\n  'N.Promo' is confirmed for", summary, StringComparison.Ordinal);
    }

    /// <summary>A person can confirm or skip a class that the scan does not count.</summary>
    [Fact]
    public void Decisions_WorkForAnUnclearClass()
    {
        Map();

        var confirm = Run("migrate", "map", "confirm", "N.Hero", Id(1).ToString(), "--file", MappingPath);
        Map();
        var confirmed = GetEntry("N.Hero");
        var skip = Run("migrate", "map", "skip", "N.Hero", "--file", MappingPath);
        var (_, summary, _) = Map();

        Assert.Equal((CommandLine.Success, CommandLine.Success), (confirm.ExitCode, skip.ExitCode));
        Assert.Equal((MappingState.Confirmed, (Guid?)Id(1)), confirmed);
        Assert.Equal((MappingState.Skipped, null), GetEntry("N.Hero"));
        Assert.Contains("May be a model: 0\n", summary, StringComparison.Ordinal);
    }

    /// <summary>A decision that cannot be right changes nothing.</summary>
    [Theory]
    [InlineData("confirm Promo 00000000-0000-0000-0000-000000000001", "no class or interface 'Promo'")]
    [InlineData("confirm N.Teaser 00000000-0000-0000-0000-000000000001", "'N.Teaser' is already an Axlis class")]
    [InlineData("confirm N.Promo 00000000-0000-0000-0000-000000000009", "no template with the ID")]
    [InlineData("confirm N.Promo Banner", "no template 'Banner'")]
    [InlineData("skip Promo", "no class or interface 'Promo'")]
    public void Decisions_AreChecked(string args, string message)
    {
        Map();
        var before = File.ReadAllText(MappingPath);

        var (exitCode, output, error) = Run(["migrate", "map", .. args.Split(' '), "--file", MappingPath]);

        Assert.Equal((CommandLine.Failed, ""), (exitCode, output));
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(MappingPath));
    }

    /// <summary>Without a mapping file, the message says what to run.</summary>
    [Fact]
    public void Skip_NeedsAMappingFile()
    {
        var (exitCode, _, error) = Run("migrate", "map", "skip", "N.Promo", "--file", MappingPath);

        Assert.Equal(CommandLine.Failed, exitCode);
        Assert.Contains("Run 'axlis migrate map' first", error, StringComparison.Ordinal);
    }

    /// <summary>A mapping file with a mistake has decisions of people, so it is not replaced.</summary>
    [Fact]
    public void Map_DoesNotReplaceABrokenFile()
    {
        Write("axlis-migration.json", "<<<<<<< HEAD");

        var (exitCode, _, error) = Map();

        Assert.Equal(CommandLine.Failed, exitCode);
        Assert.Contains("is not valid", error, StringComparison.Ordinal);
        Assert.Equal("<<<<<<< HEAD", File.ReadAllText(MappingPath));
    }

    /// <summary>Wrong arguments are named, not ignored.</summary>
    [Theory]
    [InlineData("a", "needs the option '--catalog'")]
    [InlineData("--catalog x", "needs one folder")]
    [InlineData("a --catalog", "'--catalog' needs a value")]
    [InlineData("a --catalog --json", "'--catalog' needs a value")]
    [InlineData("a --catalog x --catalog y", "'--catalog' is there twice")]
    [InlineData("confirm N.Promo", "needs a model and a template")]
    [InlineData("confirm N.Promo x --json", "Unknown option '--json'")]
    [InlineData("skip", "needs one model")]
    public void Arguments_AreChecked(string args, string message)
    {
        var (exitCode, _, error) = Run(["migrate", "map", .. args.Split(' ')]);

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

    private (int ExitCode, string Output, string Error) Map(params string[] more)
        => Run(["migrate", "map", Path.Combine(_folder, "src"), "--catalog", CatalogPath, "--file", MappingPath, .. more]);

    private (MappingState State, Guid? TemplateId) GetEntry(string name)
    {
        var entry = MappingFile.Load(MappingPath).Models.Single(model => model.Model == name);
        return (entry.State, entry.TemplateId);
    }

    private void SaveCatalog(params CatalogTemplate[] templates)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath)!);
        new TemplateCatalog(templates).Save(CatalogPath);
    }

    private void Write(string file, string text)
    {
        var path = Path.Combine(_folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
