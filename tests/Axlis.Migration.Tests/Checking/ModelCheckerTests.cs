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
    [InlineData("public class Base : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); } " + Template1 + "public class Row : Base { }", "has the field 'Gone'")]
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

    /// <summary>A class below an Axlis class that was not converted is an error, with or without an entry.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HalfConvertedClass_IsAnError(bool isMapped)
    {
        var entries = isMapped
            ? new[] { new MappedModel { Model = "N.Page", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/sitecore/templates/Row" } }
            : [];

        var result = Check(Template1 + "public class Row : ExtendedItem { } public class Page : Row { public string Text { get; set; } }", entries);

        var finding = Assert.Single(result.Findings, found => found.Level == CheckLevel.Error);
        Assert.Equal("N.Page", finding.Model);
        Assert.Contains("is not converted", finding.Text, StringComparison.Ordinal);
    }

    /// <summary>A field of a base class without a template is enough in one of the derived classes.</summary>
    [Theory]
    [InlineData("Title", 0)]
    [InlineData("Gone", 1)]
    public void BaseClassMember_IsReportedOnceAndOnlyWhenNoDerivedClassHasTheField(string field, int errors)
    {
        var result = CheckThreeTemplates(
            "public class Base : ExtendedItem { public string A => GetField<TextField>(\"" + field + "\"); } "
            + Template1 + "public class Row : Base { } [SitecoreTemplate(\"00000000-0000-0000-0000-000000000002\")] public class Page : Base { } "
            + "[SitecoreTemplate(\"00000000-0000-0000-0000-000000000003\")] public class Card : Base { }");

        Assert.Equal(errors, result.Findings.Count(found => found.Level == CheckLevel.Error));
        Assert.All(result.Findings, finding => Assert.Equal("N.Base", finding.Model));
    }

    /// <summary>A base class with its own template is checked there only.</summary>
    [Fact]
    public void BaseClassWithATemplate_IsCheckedThereOnly()
    {
        var result = CheckThreeTemplates(
            Template1 + "public class Row : ExtendedItem { public string A => GetField<TextField>(\"Title\"); } "
            + "[SitecoreTemplate(\"00000000-0000-0000-0000-000000000002\")] public class Page : Row { }");

        Assert.Empty(result.Findings);
    }

    /// <summary>A Droplist stores a name, so a field class that expects IDs reads nothing.</summary>
    [Theory]
    [InlineData("Droplist", "ItemReferenceField")]
    [InlineData("Grouped Droplist", "MultilistField")]
    public void Droplist_DoesNotFitAReference(string type, string fieldClass)
    {
        WriteCode(Template1 + "public class Row : ExtendedItem { public object A => GetField<" + fieldClass + ">(\"Choice\"); }");
        var catalog = new TemplateCatalog([Template(1, "Row", fields: [new CatalogField { Id = Id(103), Name = "Choice", Type = type, Section = "Data", Shared = false, Unversioned = false }])]);

        var result = ModelChecker.Check(Path.Combine(_folder, "src"), new MappingFile("src", "templates.json", []), catalog);

        Assert.Contains("does not fit", Assert.Single(result.Findings).Text, StringComparison.Ordinal);
    }

    /// <summary>An export often lacks Sitecore's own fields, so they are not reported.</summary>
    [Theory]
    [InlineData("public System.DateTime? A => GetField<DateField>(\"__Updated\");")]
    [InlineData("[SitecoreField(\"__Display Name\")] public string A => GetField<TextField>(\"__Display Name\");")]
    public void StandardFields_AreNotReported(string member)
        => Assert.Empty(Check(Template1 + "public class Row : ExtendedItem { " + member + " }").Findings);

    /// <summary>A field can be in a base template that the catalog lacks, so it is only a warning then.</summary>
    [Fact]
    public void MissingFieldOfAnIncompleteCatalog_IsAWarning()
    {
        WriteCode(Template1 + "public class Row : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); "
            + "[SitecoreField(\"Also\")] public string B => GetField<TextField>(\"Also\"); }");
        var catalog = new TemplateCatalog([Template(1, "Row", baseIds: [Id(9)])]);

        var result = ModelChecker.Check(Path.Combine(_folder, "src"), new MappingFile("src", "templates.json", []), catalog);

        Assert.Equal(2, result.Findings.Count);
        Assert.All(result.Findings, finding => Assert.Equal(CheckLevel.Warning, finding.Level));
        Assert.False(result.HasErrors);
    }

    /// <summary>The standard template is not in an export of a project, and nothing of the project is behind it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingFieldWithOnlyTheStandardTemplateMissing_IsAnError(bool isStandardThere)
    {
        WriteCode(Template1 + "public class Row : ExtendedItem { public string A => GetField<TextField>(\"Gone\"); }");
        var standard = TemplateCatalog.StandardTemplateId;
        var row = Template(1, "Row", [standard]);
        // With the standard template in the catalog, its own bases are still not there.
        var catalog = new TemplateCatalog(isStandardThere
            ? [row, new CatalogTemplate { Id = standard, Name = "Standard template", Path = "/sitecore/templates/System/Templates/Standard template", BaseTemplateIds = [Id(9)], Fields = [] }]
            : [row]);

        var result = ModelChecker.Check(Path.Combine(_folder, "src"), new MappingFile("src", "templates.json", []), catalog);

        var finding = Assert.Single(result.Findings);
        Assert.Equal(CheckLevel.Error, finding.Level);
        Assert.DoesNotContain("base templates", finding.Text, StringComparison.Ordinal);
    }

    /// <summary>A second field as a fallback is fine when the property also reads its own field.</summary>
    [Theory]
    [InlineData("Count", 0)]
    [InlineData("Tree", 1)]
    public void FallbackField_IsOnlyCheckedForExistence(string fallback, int errors)
    {
        var result = Check(Template1 + "public class Row : ExtendedItem { [SitecoreField(\"Title\")] public string A => "
            + "GetField<TextField>(\"Title\") ?? GetField<TextField>(\"" + fallback + "\"); }");

        Assert.Equal(errors, result.Findings.Count);
        Assert.All(result.Findings, finding => Assert.Contains("has no field", finding.Text, StringComparison.Ordinal));
    }

    /// <summary>A property of a base class is fine when the derived classes that have the field override it.</summary>
    [Theory]
    [InlineData("public override string Title { get => GetField<TextField>(\"Title\"); set { } }", 0)]
    [InlineData("", 1)]
    public void OverriddenBaseProperty_NeedsNoCode(string member, int errors)
    {
        var result = CheckThreeTemplates(
            "public class Base : ExtendedItem { public virtual string Title { get; set; } } "
            + Template1 + "public class Row : Base { " + member + " }");

        Assert.Equal(errors, result.Findings.Count(found => found.Level == CheckLevel.Error));
    }

    // Only the first template has the field 'Title'.
    private CheckResult CheckThreeTemplates(string code)
    {
        WriteCode(code);
        var catalog = new TemplateCatalog([Template(1, "Row", fields: [Field(101, "Title")]), Template(2, "Page"), Template(3, "Card")]);
        return ModelChecker.Check(Path.Combine(_folder, "src"), new MappingFile("src", "templates.json", []), catalog);
    }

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
