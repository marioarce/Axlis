using System.Text.Json;
using Axlis.Cli;
using Axlis.Migration.Catalog;
using Axlis.Migration.Checking;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Checking;

/// <summary>Tests for <c>axlis migrate check</c>: one for each kind of finding.</summary>
public sealed class ModelCheckerTests : IDisposable
{
    private const string Usings = "using System; using System.Collections.Generic; using Axlis.ORM.Attributes; using Axlis.ORM.Core; "
        + "using Axlis.ORM.Core.FieldTypes; using Glass.Mapper.Sc;\n";

    private const string Template1 = "[SitecoreTemplate(\"00000000-0000-0000-0000-000000000001\")] ";
    private const string FieldId = "\"00000000-0000-0000-0000-000000000101\"";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-check-").FullName;

    /// <summary>Makes the project folder.</summary>
    public ModelCheckerTests() => Directory.CreateDirectory(Path.Combine(_folder, "src"));

    private string MappingPath => Path.Combine(_folder, "axlis-migration.json");

    /// <summary>Each mistake that leaves a property empty is an error.</summary>
    [Theory]
    [InlineData("[SitecoreTemplate(\"00000000-0000-0000-0000-000000000009\")] public class Row : ExtendedItem { }", "no template with the ID")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); }", "has no field 'Gone'")]
    [InlineData(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Gone\")] public string A => \"\"; }", "has no field 'Gone'")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string A() => this.GetField<TextField>(\"Gone\"); }", "has no field 'Gone'")]
    [InlineData(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Old\", FieldId = " + FieldId + ")] public string A => GetField<TextField>(\"Old\"); }", "'Old' is now called 'Title'")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public bool A => GetField<BooleanField>(\"Title\"); }", "'BooleanField' does not fit")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public object A => GetField<ImageField>(\"Title\"); }", "'ImageField' does not fit")]
    [InlineData(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Title\")] public string A => GetField<TextField>(\"Count\"); }", "in '[SitecoreField]' and 'Count' in 'GetField'")]
    [InlineData(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Title\")] public string A { get; set; } }", "has '[SitecoreField]' and no code")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string Title { get; set; } }", "has no code")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string Title { get; } }", "has no code")]
    [InlineData("public class Base : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); } " + Template1 + "public class Row : Base { }", "has no field 'Gone'")]
    public void Mistake_IsAnError(string code, string expected)
    {
        var result = Check(code);

        var finding = Assert.Single(result.Findings, found => found.Level == CheckLevel.Error);
        Assert.Contains(expected, finding.Text, StringComparison.Ordinal);
        Assert.Equal("Models.cs", finding.Location.File);
    }

    /// <summary>Code that reads its fields as the template says gives no findings.</summary>
    [Theory]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string A => GetField<TextField>(\"title\"); public int Count => GetField<IntegerField>(\"Count\"); }")]
    [InlineData(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Title\", FieldId = " + FieldId + ")] public string A { get => TryGetOverride(out string v) ? v : GetField<TextField>(\"Title\"); set => SetOverride(value); } }")]
    [InlineData(Template1 + "public class Row : ExtendedItem { public string Note { get; set; } public object A => typeof(string).GetField(\"Empty\"); }")]
    [InlineData("public abstract class Base : ExtendedItem { public abstract string Title { get; set; } } " + Template1 + "public class Row : Base { public override string Title { get => GetField<TextField>(\"Title\"); set { } } }")]
    public void CorrectCode_HasNoFindings(string code) => Assert.Empty(Check(code).Findings);

    /// <summary>A class without a template in the code takes the one of the mapping file.</summary>
    [Fact]
    public void Template_ComesFromTheMappingFile()
    {
        var result = Check(
            "public class Row : ExtendedItem { public string Title { get; set; } }",
            new MappedModel { Model = "N.Row", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/sitecore/templates/Row" });

        Assert.True(result.HasErrors);
    }

    /// <summary>A shared template and a class without any template are information.</summary>
    [Fact]
    public void SharedAndMissingTemplates_AreInformation()
    {
        var result = Check(Template1 + "public class Row : ExtendedItem { } " + Template1 + "public class Other : ExtendedItem { } "
            + "public class Loose : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); }");

        Assert.All(result.Findings, finding => Assert.Equal(CheckLevel.Information, finding.Level));
        Assert.Equal(2, result.Findings.Count);
        Assert.Equal(3, result.Classes);
    }

    /// <summary>What still needs the old library is a warning.</summary>
    [Fact]
    public void OldUses_AreWarnings()
    {
        var result = Check(Template1 + "public class Row : ExtendedItem { } "
            + "[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType] public class Old { public virtual Row Row { get; set; } } "
            + "public class Page { public object Get(ISitecoreService service) => service.GetItem<Row>(\"/x\"); }");

        Assert.Equal([CheckLevel.Warning, CheckLevel.Warning], result.Findings.Select(finding => finding.Level));
        Assert.False(result.HasErrors);
    }

    /// <summary>A freshly converted project gives no findings. A renamed field then fails the command.</summary>
    [Fact]
    public void Command_FailsForARenamedField()
    {
        WriteCode("[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType(TemplateId = \"00000000-0000-0000-0000-000000000001\")] public class Row { public virtual string Title { get; set; } }");
        var mapping = new MappingFile("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(Path.Combine(_folder, "src")), Catalog(), []).Models);
        mapping.Save(MappingPath);
        ModelConverter.Convert(Path.Combine(_folder, "src"), mapping, Catalog(), ["N.Row"]).Save(Path.Combine(_folder, "src"));
        Catalog().Save(Path.Combine(_folder, "templates.json"));

        var (exit, output) = Run("migrate", "check", "--file", MappingPath);
        Assert.Equal(CommandLine.Success, exit);
        Assert.Contains("No findings.", output);

        Catalog("Headline").Save(Path.Combine(_folder, "templates.json"));
        (exit, output) = Run("migrate", "check", "--file", MappingPath);
        Assert.Equal(CommandLine.Failed, exit);
        Assert.Contains("'Title' is now called 'Headline'", output);

        (exit, output) = Run("migrate", "check", "--json", "--file", MappingPath);
        Assert.Equal(CommandLine.Failed, exit);
        Assert.Equal(1, JsonDocument.Parse(output).RootElement.GetProperty("findings").GetArrayLength());
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static TemplateCatalog Catalog(string title = "Title")
        => new([Template(1, "Row", fields: [Field(101, title), Field(102, "Count")])]);

    private static (int Exit, string Output) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = CommandLine.Run(args, output, error);
        return (exit, output.ToString() + error);
    }

    private void WriteCode(string code)
        => File.WriteAllText(Path.Combine(_folder, "src", "Models.cs"), Usings + "namespace N { " + code + "\n}");

    private CheckResult Check(string code, params MappedModel[] entries)
    {
        WriteCode(code);
        return ModelChecker.Check(Path.Combine(_folder, "src"), new MappingFile("src", "templates.json", entries), Catalog());
    }
}
