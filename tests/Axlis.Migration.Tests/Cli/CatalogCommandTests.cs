using Axlis.Cli;
using Axlis.Migration.Catalog;
using Axlis.Migration.Tests.Catalog;

namespace Axlis.Migration.Tests.Cli;

/// <summary>Tests for <c>axlis migrate catalog</c>.</summary>
public sealed class CatalogCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-catalog-command-").FullName;

    private string Items => Path.Combine(_folder, "items");

    private string Output => Path.Combine(_folder, "templates.json");

    /// <summary>The command writes the catalog that the engine reads, and says what is missing.</summary>
    [Fact]
    public void Catalog_WritesTheFileAndASummary()
    {
        SampleItems.Write(Items, ".yml", SampleItems.Unicorn);

        var (exit, output, error) = Run("migrate", "catalog", Items, "--output", Output);

        Assert.Equal(CommandLine.Success, exit);
        Assert.Empty(error);
        Assert.Equal(SerializedItemsSourceTests.ExpectedJson.ReplaceLineEndings("\n"), File.ReadAllText(Output));
        var catalog = TemplateCatalog.Load(Output);
        Assert.Contains($"with {catalog.Templates.Count} templates", output, StringComparison.Ordinal);
        Assert.Contains("Base templates that the folder does not have\n  {00000000-0000-0000-0000-000000000009}: used by ", output, StringComparison.Ordinal);
    }

    /// <summary>An older catalog is replaced.</summary>
    [Fact]
    public void Catalog_ReplacesACatalog()
    {
        SampleItems.Write(Items, ".yml", SampleItems.SitecoreCli);
        new TemplateCatalog([]).Save(Output);

        var (exit, _, _) = Run("migrate", "catalog", Items, "--output", Output);

        Assert.Equal(CommandLine.Success, exit);
        Assert.NotEmpty(TemplateCatalog.Load(Output).Templates);
    }

    /// <summary>Any other file stays as it is.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("public class Page { }")]
    [InlineData("{ \"name\": \"other\" }")]
    public void Catalog_KeepsAFileThatIsNoCatalog(string content)
    {
        SampleItems.Write(Items, ".yml", SampleItems.Unicorn);
        File.WriteAllText(Output, content);

        var (exit, _, error) = Run("migrate", "catalog", Items, "--output", Output);

        Assert.Equal(CommandLine.Failed, exit);
        Assert.Contains("is not replaced", error, StringComparison.Ordinal);
        Assert.Equal(content, File.ReadAllText(Output));
    }

    /// <summary>A folder without templates gives no file, and so does a folder that does not exist.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Catalog_WritesNothingWithoutTemplates(bool exists)
    {
        if (exists)
        {
            Directory.CreateDirectory(Items);
        }

        var (exit, _, error) = Run("migrate", "catalog", Items, "--output", Output);

        Assert.Equal(CommandLine.Failed, exit);
        Assert.StartsWith("The command failed.", error, StringComparison.Ordinal);
        Assert.False(File.Exists(Output));
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static (int Exit, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = CommandLine.Run(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }
}
