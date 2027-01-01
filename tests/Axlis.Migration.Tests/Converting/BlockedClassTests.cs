using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>One test for each reason that leaves a class as it is.</summary>
public sealed class BlockedClassTests : IDisposable
{
    private const string Usings = "using System; using System.Collections.Generic; using Axlis.ORM.Attributes; using Axlis.ORM.Core; "
        + "using Axlis.ORM.Core.FieldTypes; using Glass.Mapper.Sc.Configuration.Attributes; using Glass.Mapper.Sc.Maps; "
        + "using Glass.Mapper.Sc.Configuration;\n";

    private const string Id1 = "00000000-0000-0000-0000-000000000001";
    private const string Type = "[SitecoreType(TemplateId = \"" + Id1 + "\")] ";
    private const string Title = "public virtual string Title { get; set; }";
    private const string Row = Type + "public class Row { " + Title + " }";
    private const string NewBase = "public class New : ExtendedItem { } ";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-blocked-").FullName;

    /// <summary>The class stays as it is, and the reason says why.</summary>
    [Theory]
    [InlineData(Type + "public record Row { " + Title + " }", null, "Only classes can be converted")]
    [InlineData(Row + " public class Row { }", null, "declared more than once")]
    [InlineData("[SitecoreType(TemplateId = \"" + Id1 + "\", EnforceTemplate = SitecoreEnforceTemplate.Template)] public class Row { " + Title + " }", null, "'[SitecoreType]' has the setting 'EnforceTemplate'")]
    [InlineData("[SitecoreType(TemplateId = \"" + Id1 + "\", Cachable = true)] public class Row { " + Title + " }", null, "'[SitecoreType]' has the setting 'Cachable'")]
    [InlineData("[SitecoreType(TemplateId = \"" + Id1 + "\", BranchId = \"" + Id1 + "\")] public class Row { " + Title + " }", null, "'[SitecoreType]' has the setting 'BranchId'")]
    [InlineData("[SitecoreNode] " + Row, null, "'[SitecoreNodeAttribute]' on the class")]
    [InlineData(Row + " public class RowMap : SitecoreGlassMap<Row> { public override void Configure() { Map(x => x.Cachable()); } }", null, "The map of the class has 'Cachable'")]
    [InlineData("public class Old { } " + Type + "public class Row : Old { " + Title + " }", "N.Gone", "does not have this class")]
    [InlineData("public class Old { } public class New { } " + Type + "public class Row : Old { " + Title + " }", "N.New", "has to derive from 'ExtendedItem'")]
    [InlineData("public interface IRow { } public class Old : IRow { } " + NewBase + Type + "public class Row : Old { " + Title + " }", "N.New", "has to implement 'N.IRow'")]
    [InlineData("public class Old<T> { } " + NewBase + Type + "public class Row : Old<int> { " + Title + " }", "N.New", "is generic")]
    [InlineData("public class Old { } " + Type + "public class Row : Old { " + Title + " }", null, "add { \"from\": \"N.Old\"")]
    [InlineData(Type + "public class Row : Missing { " + Title + " }", null, "does not have its base class 'Missing'")]
    [InlineData(Type + "public class Row : System.EventArgs { " + Title + " }", null, "needs a new one")]
    [InlineData("public class Old { public virtual void Render() { } } " + NewBase + Type + "public class Row : Old { public override void Render() { } }", "N.New", "'Render' overrides a member")]
    [InlineData(Type + "public class Row {\n#if DEBUG\n" + Title + "\n#endif\n}", null, "'#if' inside the class")]
    [InlineData(Type + "public class Row { public string Title { get { return \"\"; } set { } } }", null, "has code and a setter")]
    [InlineData(Type + "public class Row { [SitecoreField(\"Title\", ReadOnly = true)] " + Title + " }", null, "has the setting 'ReadOnly'")]
    [InlineData(Type + "public class Row { [SitecoreField(\"Nothing\")] " + Title + " }", null, "has no field 'Nothing'")]
    [InlineData(Type + "public class Row { public virtual byte[] Title { get; set; } }", null, "'Title':")]
    [InlineData(Type + "public class Row { public virtual string Title { get; /* kept */ set; } }", null, "comment or a directive")]
    [InlineData(Type + "public class Row { public virtual IEnumerable<Row> Children { get; set; } }", null, "holds the children")]
    [InlineData(Type + "public class Row { [SitecoreQuery(\".\")] public virtual string Title { get; set; } }", null, "'[SitecoreQueryAttribute]' on 'Title'")]
    [InlineData(Type + "public class Row { [SitecoreInfo(SitecoreInfoType.Url)] public virtual string Link { get; set; } }", null, "'Link' is filled from the item")]
    [InlineData(Type + "public class Row { public Row() { Title = \"\"; } " + Title + " }", null, "A constructor sets 'Title'")]
    [InlineData(Type + "public class Row { " + Title + " public virtual string { }", null, "syntax error")]
    public void Class_IsBlocked(string code, string? newBase, string reason)
    {
        var model = Convert(code, newBase);

        Assert.Equal(ConversionState.Blocked, model.State);
        Assert.Contains(model.Reasons, found => found.Text.Contains(reason, StringComparison.Ordinal));
    }

    /// <summary>Settings that say where the template is, or that only matter for code first, do not block.</summary>
    [Theory]
    [InlineData("TemplateId = \"" + Id1 + "\", AutoMap = true")]
    [InlineData("TemplateId = \"" + Id1 + "\", CodeFirst = true, TemplateName = \"Row\"")]
    [InlineData("true, \"" + Id1 + "\"")]
    public void SettingsWithoutEffectOnReading_AreDropped(string arguments)
    {
        var model = Convert("[SitecoreType(" + arguments + ")] public class Row { " + Title + " }", null);

        Assert.Equal(ConversionState.Converted, model.State);
    }

    /// <summary>A template that the catalog no longer has, or has only in part, blocks the class.</summary>
    [Theory]
    [InlineData(2, "does not have the template")]
    [InlineData(1, "lacks base templates")]
    public void Catalog_ThatDoesNotFit_Blocks(int template, string reason)
    {
        File.WriteAllText(Path.Combine(_folder, "Models.cs"), Usings + "namespace N { " + Row + " }");
        var mapping = new MappingFile("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), Catalog(), []).Models);
        var other = new TemplateCatalog([Template(template, "Row", [Id(9)])]);

        var model = Assert.Single(ModelConverter.Convert(_folder, mapping, other, ["N.Row"]).Models);

        Assert.Contains(model.Reasons, found => found.Text.Contains(reason, StringComparison.Ordinal));
    }

    /// <summary>Only a field of Sitecore itself can be missing because the standard template is missing.</summary>
    [Theory]
    [InlineData("Gone", "The template has no field 'Gone'")]
    [InlineData("__Updated", "lacks base templates")]
    public void Catalog_WithoutTheStandardTemplate_ExplainsTheMissingField(string field, string reason)
    {
        File.WriteAllText(Path.Combine(_folder, "Models.cs"), Usings + "namespace N { " + Type
            + "public class Row { [SitecoreField(\"" + field + "\")] public virtual string Stamp { get; set; } } }");
        var mapping = new MappingFile("src", "templates.json", [new MappedModel { Model = "N.Row", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/sitecore/templates/Row" }]);
        var other = new TemplateCatalog([Template(1, "Row", [TemplateCatalog.StandardTemplateId])]);

        var model = Assert.Single(ModelConverter.Convert(_folder, mapping, other, ["N.Row"]).Models);

        Assert.Contains(model.Reasons, found => found.Text.Contains(reason, StringComparison.Ordinal));
    }

    /// <summary>A property without code that stays does not keep its Glass Mapper attribute.</summary>
    [Fact]
    public void IgnoredProperty_LosesItsAttribute()
    {
        var model = Convert(Type + "public class Row { [SitecoreIgnore] " + Title + " }", null, out var text);

        Assert.Equal(ConversionState.Converted, model.State);
        Assert.DoesNotContain("SitecoreIgnore", text);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static TemplateCatalog Catalog() => new([Template(1, "Row", fields: Field(101, "Title"))]);

    private ModelConversion Convert(string code, string? newBase) => Convert(code, newBase, out _);

    // The text is what the first file looks like after the change.
    private ModelConversion Convert(string code, string? newBase, out string text)
    {
        File.WriteAllText(Path.Combine(_folder, "Models.cs"), Usings + "namespace N { " + code + "\n}");
        var mapping = new MappingFile("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), Catalog(), []).Models);
        var old = code.Contains("class Old<T>", StringComparison.Ordinal) ? "N.Old<T>" : "N.Old";
        mapping = new MappingFile(
            mapping.Source, mapping.Catalog,
            mapping.Models.Any(entry => entry.Model == "N.Row")
                ? mapping.Models
                : [.. mapping.Models, new MappedModel { Model = "N.Row", State = MappingState.Confirmed, TemplateId = Id(1) }],
            newBase == null ? [] : [new BaseClassMapping(old, newBase)],
            []);
        var result = ModelConverter.Convert(_folder, mapping, Catalog(), ["N.Row"]);
        text = result.Files.Count > 0 ? result.Files[0].After : string.Empty;
        return result.Models.Single(model => model.Model == "N.Row");
    }
}
