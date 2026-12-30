using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Planning;

/// <summary>Tests for classes below a class that a person already converted.</summary>
public sealed class BaseClassConvertedByHandTests : IDisposable
{
    private const string Converted = """
        [SitecoreTemplate("00000000-0000-0000-0000-000000000001")]
        public class Row : ExtendedItem { public string Title => GetField<TextField>("Title"); }
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-base-").FullName;

    /// <summary>A class that still has Glass Mapper properties stays in the mapping file and in the plan.</summary>
    [Theory]
    [InlineData("public class Page : Row { public virtual string Text { get; set; } }")]
    [InlineData("public class Page : Row { public string Text { get; } }")]
    [InlineData("[SitecoreType] public class Page : Row { }")]
    [InlineData("public class Page : Row { public override string Title { get; set; } }")]
    public void DerivedClass_IsStillToConvert(string page)
    {
        var report = Scan(Converted + page);
        var mapping = new MappingFile(
            "src", "templates.json", ModelMapper.Map(report, new([Template(2, "Page")]), []).Models);

        Assert.False(report.Models.Single(model => model.Name == "N.Page").IsConverted);
        Assert.Contains(mapping.Models, entry => entry.Model == "N.Page");
        Assert.Equal(["N.Page"], MigrationPlanner.CreatePlan(report, mapping).Batches.SelectMany(batch => batch.Models).Select(model => model.Model));
        Assert.Equal(1, MigrationPlanner.GetStatus(report, mapping).Converted);
    }

    /// <summary>Classes that a person wrote for Axlis are converted.</summary>
    [Theory]
    [InlineData("""[SitecoreTemplate("00000000-0000-0000-0000-000000000002")] public class Page : Row { public string Note { get; set; } }""")]
    [InlineData("public class Page : Row { public string Text => GetField<TextField>(\"Text\"); }")]
    [InlineData("public class Page : Row { private string _text; public string Text { get { return _text; } set { _text = value; } } }")]
    [InlineData("public class Page : Row { }")]
    // The compiler gives a record below a record an override that has no source.
    [InlineData("public abstract record Rec : Axlis.ORM.IExtendedItem { } public record Page : Rec { }")]
    public void DerivedAxlisClass_IsConverted(string page)
        => Assert.True(Scan(Converted + page).Models.Single(model => model.Name == "N.Page").IsConverted);

    /// <summary>A base class with a template is converted with its derived classes, not by hand.</summary>
    [Fact]
    public void Map_DoesNotAskToConvertABaseWithTemplateByHand()
    {
        var report = Scan("""
            [SitecoreType(TemplateId = "00000000-0000-0000-0000-000000000001")] public class Row { }
            [SitecoreType] public class Page : Row { public virtual string Text { get; set; } }
            """);

        var row = ModelMapper.Map(report, new([Template(1, "Row")]), []).Models.Single(model => model.Model == "N.Row");

        Assert.Equal(MappingState.Matched, row.State);
        Assert.EndsWith("so they are converted in the same batch.", row.Reason, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private ScanReport Scan(string code)
    {
        File.WriteAllText(
            Path.Combine(_folder, "Models.cs"),
            "using Axlis.ORM.Attributes; using Axlis.ORM.Core; using Axlis.ORM.Core.FieldTypes; "
                + $"using Glass.Mapper.Sc.Configuration.Attributes; namespace N {{ {code} }}");
        return CodeScanner.ScanFolder(_folder);
    }
}
