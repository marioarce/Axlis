using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
using Axlis.Migration.Scanning;
using Axlis.ORM.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Tests for the conversion of whole classes.</summary>
public sealed class ModelConverterTests : IDisposable
{
    private const string Usings = "using Axlis.ORM.Attributes; using Axlis.ORM.Core; using Axlis.ORM.Core.FieldTypes; "
        + "using Glass.Mapper.Sc.Configuration.Attributes;\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-convert-").FullName;

    private readonly TemplateCatalog _catalog = new(
        [
            Template(1, "Row", fields: Field(101, "Title")),
            Template(2, "Page", [Id(1)], Field(102, "Text")),
            Template(3, "Teaser", [Id(2)], Field(103, "Summary")),
            Template(4, "Card", fields: [Field(104, "Other"), Link(106, "Tile")]),
            Template(5, "Tile", fields: Link(105, "Next")),
        ]);

    /// <summary>A project is converted batch by batch until nothing is left, and the result compiles.</summary>
    [Fact]
    public void Project_IsConvertedBatchByBatch()
    {
        Write($$"""
            namespace N {
            {{Class("Row", 1, "public virtual string Title { get; set; }")}}
            {{Class("Page : Row", 2, "public virtual string Text { get; set; }")}}
            {{Class("Teaser : Page", 3, "public virtual string Summary { get; set; }")}}
            {{Class("Card", 4, "public virtual string Other { get; set; } public virtual Tile Tile { get; set; }")}}
            {{Class("Tile", 5, "public virtual Card Next { get; set; }")}}
            }
            """);
        var mapping = Map();

        for (var batches = 0; ; batches++)
        {
            var plan = MigrationPlanner.CreatePlan(CodeScanner.ScanFolder(_folder), mapping, batchSize: 1);
            if (plan.Batches.Count == 0)
            {
                break;
            }

            Assert.True(batches < 10, "The plan does not get empty.");
            var names = plan.Batches[0].Models.Select(model => model.Model).ToList();
            var result = Convert(mapping, names);
            Assert.All(result.Models, model => Assert.True(
                model.State == ConversionState.Converted, model.Model + ": " + string.Join(" ", model.Reasons.Select(reason => reason.Text))));
            result.Save(_folder);
        }

        AssertCompiles();
        var again = Convert(mapping, mapping.Models.Select(model => model.Model));
        Assert.All(again.Models, model => Assert.Equal(ConversionState.Skipped, model.State));
        Assert.Empty(again.Files);
    }

    /// <summary>One property that cannot be converted leaves the whole class as it is.</summary>
    [Fact]
    public void Class_IsConvertedAsAWholeOrNotAtAll()
    {
        Write($$"""
            namespace N {
            {{Class("Row", 1, "public virtual string Title { get; set; } public virtual byte[] Data { get; set; }")}}
            }
            """);
        var catalog = new TemplateCatalog([Template(1, "Row", fields: [Field(101, "Title"), Field(106, "Data")])]);

        var result = ModelConverter.Convert(_folder, Map(), catalog, ["N.Row"]);

        Assert.Equal(ConversionState.Blocked, Assert.Single(result.Models).State);
        Assert.Empty(result.Files);
    }

    /// <summary>A class does not change when a class below it is not converted with it.</summary>
    [Fact]
    public void Base_IsBlockedWithoutItsDerivedClass()
    {
        Write($$"""
            namespace N {
            {{Class("Row", 1, "public virtual string Title { get; set; }")}}
            {{Class("Page : Row", 2, "public virtual string Text { get; set; }")}}
            }
            """);

        var result = Convert(Map(), ["N.Row"]);

        Assert.Equal(ConversionState.Blocked, Assert.Single(result.Models).State);
        Assert.Empty(result.Files);
    }

    /// <summary>An override without code gets the converted form and stays an override.</summary>
    [Fact]
    public void Override_IsConvertedAndStaysAnOverride()
    {
        Write($$"""
            namespace N {
            {{Class("Row", 1, "public virtual string Title { get; set; }")}}
            {{Class("Page : Row", 2, "public override string Title { get; set; }")}}
            }
            """);

        var result = Convert(Map(), ["N.Row", "N.Page"]);
        result.Save(_folder);

        Assert.All(result.Models, model => Assert.Equal(ConversionState.Converted, model.State));
        var text = File.ReadAllText(Path.Combine(_folder, "Models.cs"));
        Assert.Contains("public override string Title", text);
        Assert.DoesNotContain("get; set;", text);
        AssertCompiles();
    }

    /// <summary>A property that hides one of a converted class would share its stored value.</summary>
    [Fact]
    public void Property_ThatHidesAConvertedOne_Blocks()
    {
        Write($$"""
            namespace N {
            {{Class("Row", 1, "public virtual string Title { get; set; }")}}
            {{Class("Page : Row", 2, "public new virtual string Title { get; set; }")}}
            }
            """);

        var result = Convert(Map(), ["N.Row", "N.Page"]);

        Assert.All(result.Models, model => Assert.Equal(ConversionState.Blocked, model.State));
        Assert.Empty(result.Files);
    }

    /// <summary>A class below a class that a person converted can be converted.</summary>
    [Fact]
    public void Class_BelowAHandConvertedClass_IsConverted()
    {
        Write($$"""
            namespace N {
            [SitecoreTemplate("00000000-0000-0000-0000-000000000001")]
            public class Row : ExtendedItem { public string Title => GetField<TextField>("Title"); }
            {{Class("Page : Row", 2, "public virtual string Text { get; set; }")}}
            }
            """);

        var result = Convert(Map(), ["N.Page"]);
        result.Save(_folder);

        Assert.Equal(ConversionState.Converted, Assert.Single(result.Models).State);
        AssertCompiles();
    }

    /// <summary>The new base class of 'baseClasses' has to take what the old class filled from the item.</summary>
    [Theory]
    [InlineData("private string _language; public string Language { get { return _language; } set { _language = value; } }", ConversionState.Converted)]
    [InlineData("private string _language; public string Language { get { return _language; } private set { _language = value; } }", ConversionState.Blocked)]
    [InlineData("public string Language => \"en\";", ConversionState.Blocked)]
    public void ItemProperty_NeedsTheSetterInTheNewBase(string member, ConversionState expected)
    {
        Write($$"""
            namespace N {
            public class OldBase { }
            public class ProjectItem : ExtendedItem { {{member}} }
            {{Class("Row : OldBase", 1, "[SitecoreInfo(SitecoreInfoType.Language)] public virtual string Language { get; set; }")}}
            }
            """);
        var mapping = Map();
        mapping = new MappingFile(mapping.Source, mapping.Catalog, mapping.Models, [new BaseClassMapping("N.OldBase", "N.ProjectItem")], []);

        var result = Convert(mapping, ["N.Row"]);

        var model = Assert.Single(result.Models);
        Assert.True(expected == model.State, string.Join(" ", model.Reasons.Select(reason => reason.Text)));
    }

    /// <summary>A project with a base class of its own gets the replacement, and the result compiles.</summary>
    [Fact]
    public void Project_WithItsOwnBaseClass_Compiles()
    {
        Write($$"""
            namespace N {
            using System;
            public interface ILegacy { Guid Id { get; set; } string Url { get; set; } }
            public class LegacyBase : ILegacy { public virtual Guid Id { get; set; } public virtual string Url { get; set; } }
            public class ProjectItem : ExtendedItem, ILegacy
            {
                public new virtual Guid Id
                {
                    get => TryGetOverride(out Guid value) ? value : Guid.TryParse(base.Id, out var id) ? id : Guid.Empty;
                    set => SetOverride(value);
                }

                public virtual string Url
                {
                    get => TryGetOverride(out string value) ? value : Path;
                    set => SetOverride(value);
                }
            }
            {{Class("Row : LegacyBase", 1, "public override string Url { get; set; } public virtual string Title { get; set; }")}}
            }
            """);
        var mapping = Map();
        mapping = new MappingFile(mapping.Source, mapping.Catalog, mapping.Models, [new BaseClassMapping("N.LegacyBase", "N.ProjectItem")], []);

        var result = Convert(mapping, ["N.Row"]);
        var model = Assert.Single(result.Models);
        Assert.True(model.State == ConversionState.Converted, string.Join(" ", model.Reasons.Select(reason => reason.Text)));
        result.Save(_folder);
        // The old base class stays until the last class has left it.
        var path = Path.Combine(_folder, "Models.cs");
        Assert.Contains("class Row : ProjectItem", File.ReadAllText(path));
        AssertCompiles();
    }

    /// <summary>A base class that 'baseClasses' replaces is not work that waits.</summary>
    [Fact]
    public void ReplacedBaseClass_LeavesThePlanAndTheProgress()
    {
        Write($$"""
            namespace N {
            public class ProjectItem : ExtendedItem { }
            [SitecoreType] public class OldBase { }
            {{Class("Row : OldBase", 1, "public virtual string Title { get; set; }")}}
            }
            """);
        var mapping = Map();
        mapping = new MappingFile(mapping.Source, mapping.Catalog, mapping.Models, [new BaseClassMapping("N.OldBase", "N.ProjectItem")], []);
        var report = CodeScanner.ScanFolder(_folder);

        var status = MigrationPlanner.GetStatus(report, mapping);

        Assert.Equal((1, 0), (status.Ready, status.NeedsPerson));
        Assert.DoesNotContain(
            MigrationPlanner.CreatePlan(report, mapping).Batches.SelectMany(batch => batch.Models), model => model.Model == "N.OldBase");
    }

    /// <summary>Line endings and the byte order mark stay.</summary>
    [Fact]
    public void Save_KeepsLineEndingsAndByteOrderMark()
    {
        var path = Path.Combine(_folder, "Models.cs");
        var code = Usings + "namespace N\n{\n" + Class("Row", 1, "public virtual string Title { get; set; }") + "\n}\n";
        File.WriteAllText(path, code.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));

        Convert(Map(), ["N.Row"]).Save(_folder);

        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new UTF8Encoding(true).GetPreamble(), bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.Equal(text.Count(character => character == '\n'), text.Split("\r\n").Length - 1);
        Assert.Contains("GetField<TextField>(\"Title\")", text);
    }

    private static CatalogField Link(int id, string name) => new()
    {
        Id = Id(id),
        Name = name,
        Type = "Droplink",
        Section = "Content",
        Shared = false,
        Unversioned = false,
    };

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Class(string declaration, int template, string members)
        => $"[SitecoreType(TemplateId = \"00000000-0000-0000-0000-{template:d12}\")] public class {declaration} {{ {members} }}";

    private void Write(string code) => File.WriteAllText(Path.Combine(_folder, "Models.cs"), Usings + code);

    private MappingFile Map()
        => new("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), _catalog, []).Models);

    private ConversionResult Convert(MappingFile mapping, IEnumerable<string> models)
        => ModelConverter.Convert(_folder, mapping, _catalog, models);

    // Glass Mapper is not there any more, so its using is left out.
    private void AssertCompiles()
    {
        var trees = Directory.GetFiles(_folder, "*.cs")
            .Select(path => CSharpSyntaxTree.ParseText(
                File.ReadAllText(path).Replace("using Glass.Mapper.Sc.Configuration.Attributes;", string.Empty),
                new CSharpParseOptions(LanguageVersion.CSharp7_3)));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(ExtendedItem).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        using var stream = new MemoryStream();
        var emitted = CSharpCompilation
            .Create("converted", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .Emit(stream);
        Assert.Empty(emitted.Diagnostics.Where(found => found.Severity == DiagnosticSeverity.Error).Select(found => found.ToString()));
    }
}
