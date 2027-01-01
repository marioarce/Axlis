using System.Text.Json;
using Axlis.Cli;
using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Cli;

/// <summary>Tests for <c>axlis migrate convert</c>.</summary>
public sealed class ConvertCommandTests : IDisposable
{
    private const string Code = """
        using Glass.Mapper.Sc.Configuration.Attributes;

        namespace N
        {
            [SitecoreType(TemplateId = "00000000-0000-0000-0000-000000000001")]
            public class Row
            {
                public virtual string Title { get; set; }
            }
        }

        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-cli-convert-").FullName;

    /// <summary>Creates a project with a mapping file and a catalog.</summary>
    public ConvertCommandTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        File.WriteAllText(CodePath, Code);
        new TemplateCatalog([Template(1, "Row", fields: Field(101, "Title"))]).Save(Path.Combine(_folder, "templates.json"));
        new MappingFile("src", "templates.json",
        [
            new() { Model = "N.Row", State = MappingState.Matched, TemplateId = Id(1), Template = "/sitecore/templates/Row" },
        ]).Save(MappingPath);
    }

    private string CodePath => Path.Combine(_folder, "src", "Models.cs");

    private string MappingPath => Path.Combine(_folder, "axlis-migration.json");

    /// <summary>Without --apply the changes are shown and nothing is written.</summary>
    [Fact]
    public void Convert_ShowsTheNextBatchAndWritesNothing()
    {
        var (exit, output, _) = Run("migrate", "convert", "--file", MappingPath);

        Assert.Equal(CommandLine.Success, exit);
        Assert.Contains("To convert: 1", output);
        Assert.Contains("-        public virtual string Title { get; set; }\n", output);
        Assert.Contains("+++ b/Models.cs", output);
        Assert.Contains("install Axlis.ORM.Bridge.GlassMapper.Sitecore102", output);
        Assert.Contains("Run its check page on your site first", output);
        Assert.Contains("Do not use converted classes on a real project yet", output);
        Assert.Equal(Code, File.ReadAllText(CodePath));
    }

    /// <summary>With --apply the files are written. Then the plan is empty.</summary>
    [Fact]
    public void Convert_Apply_WritesTheFiles()
    {
        var (exit, output, _) = Run("migrate", "convert", "--apply", "--file", MappingPath);

        Assert.Equal(CommandLine.Success, exit);
        Assert.Contains("Written: 1 file.", output);
        Assert.Contains("GetField<TextField>(\"Title\")", File.ReadAllText(CodePath));
        Assert.Contains("the plan is empty", Run("migrate", "convert", "--file", MappingPath).Output);
    }

    /// <summary>A model can be named. The result is also there as JSON.</summary>
    [Fact]
    public void Convert_Json()
    {
        var (exit, output, _) = Run("migrate", "convert", "N.Row", "N.Gone", "--json", "--file", MappingPath);

        Assert.Equal(CommandLine.Success, exit);
        var root = JsonDocument.Parse(output).RootElement;
        Assert.False(root.GetProperty("applied").GetBoolean());
        Assert.Equal(2, root.GetProperty("models").GetArrayLength());
        Assert.Equal("Models.cs", root.GetProperty("files")[0].GetProperty("file").GetString());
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
