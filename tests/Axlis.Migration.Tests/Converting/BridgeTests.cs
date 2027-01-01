using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Values that Glass Mapper goes on to make, and what happens when a class is converted again.</summary>
public sealed class BridgeTests : IDisposable
{
    private const string Usings = "using Axlis.ORM.Attributes; using Axlis.ORM.Core;\n"
        + "using Glass.Mapper.Sc.Configuration.Attributes;\nusing Glass.Mapper.Sc.Fields;\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-bridge-").FullName;

    private readonly TemplateCatalog _catalog = new(
        [
            Template(1, "Card", fields: [Typed(101, "Picture", "Image"), Typed(102, "Tile", "Droplink"), Typed(103, "Tiles", "Treelist")]),
            Template(2, "Tile", fields: Field(104, "Title")),
        ]);

    // Made before the first change, as 'migrate map' runs before 'convert'.
    private MappingFile? _mapping;

    private string Models => Path.Combine(_folder, "Models.cs");

    /// <summary>Glass types and classes that are not converted are read through the bridge.</summary>
    [Fact]
    public void Class_KeepsItsTypes_AndAsksGlassMapper()
    {
        Write();

        var result = Convert("N.Card");
        result.Save(_folder);

        var card = Assert.Single(result.Models);
        Assert.True(card.State == ConversionState.Converted, string.Join(" ", card.Reasons.Select(reason => reason.Text)));
        var text = File.ReadAllText(Models);
        Assert.Contains("using Axlis.ORM.Bridge.GlassMapper;", text);
        Assert.Contains("SetOverride(value = GlassBridge.Read<Image>(this));", text);
        Assert.Contains("SetOverride(value = GlassBridge.Read<Tile>(this));", text);
        Assert.Contains("SetOverride(value = GlassBridge.Read<IEnumerable<Tile>>(this));", text);
        // The type of the picture is one of Glass Mapper, so its import stays.
        Assert.Contains("using Glass.Mapper.Sc.Fields;", text);
        Assert.Equal(3, Status().BridgeReads);
        Assert.False(Status().CanRemoveOldLibrary);
    }

    /// <summary>A class that is not public to the bridge cannot be read through it.</summary>
    [Fact]
    public void Property_ThatIsNotPublic_Blocks()
    {
        Write(picture: "internal virtual Image Picture { get; set; }");

        var result = Convert("N.Card");

        Assert.Contains("has to be public", Assert.Single(Assert.Single(result.Models).Reasons).Text);
    }

    /// <summary>When the class of a value is converted later, its readers say so, and can be converted again.</summary>
    [Fact]
    public void ConvertedAgain_ReplacesTheCallsThatHaveAnAxlisFormNow()
    {
        Write();
        Convert("N.Card").Save(_folder);

        var tile = Convert("N.Tile");
        tile.Save(_folder);

        Assert.Equal(2, Assert.Single(tile.Models).Notes.Count(note => note.Text.Contains("Convert 'N.Card' again", StringComparison.Ordinal)));

        var again = Convert("N.Card");
        again.Save(_folder);

        var card = Assert.Single(again.Models);
        Assert.True(card.State == ConversionState.Converted, string.Join(" | ", card.Reasons.Concat(card.Notes).Select(note => note.Text)) + File.ReadAllText(Models));
        Assert.Contains("'Picture' still asks Glass Mapper", Assert.Single(card.Notes).Text);
        var text = File.ReadAllText(Models);
        Assert.Contains("AsItem<Tile>()", text);
        Assert.Contains("As<Tile>()", text);
        Assert.Contains("GlassBridge.Read<Image>(this)", text);
        Assert.Contains("using Axlis.ORM.Bridge.GlassMapper;", text);
        Assert.Equal(1, Status().BridgeReads);
        Assert.Empty(Convert("N.Card").Files);
    }

    /// <summary>The import of the bridge goes with the last call.</summary>
    [Fact]
    public void ConvertedAgain_WithoutCallsLeft_DropsTheImport()
    {
        Write(picture: "public virtual string Picture { get; set; }");
        Convert("N.Card").Save(_folder);

        Convert("N.Tile", "N.Card").Save(_folder);

        var text = File.ReadAllText(Models);
        Assert.DoesNotContain("Bridge", text);
        Assert.Equal(0, Status().BridgeReads);
    }

    /// <summary>Code that a person changed is not written again.</summary>
    [Fact]
    public void ConvertedAgain_KeepsCodeThatWasChangedByHand()
    {
        Write();
        Convert("N.Card").Save(_folder);
        var text = File.ReadAllText(Models).Replace("return value;", "return value ?? null;", StringComparison.Ordinal);
        File.WriteAllText(Models, text);

        var result = Convert("N.Tile", "N.Card");

        var card = result.Models.Single(model => model.Model == "N.Card");
        Assert.Equal(ConversionState.Skipped, card.State);
        Assert.Equal(2, card.Notes.Count(note => note.Text.Contains("changed by hand", StringComparison.Ordinal)));
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static CatalogField Typed(int id, string name, string type) => new()
    {
        Id = Id(id),
        Name = name,
        Type = type,
        Section = "Content",
        Shared = false,
        Unversioned = false,
    };

    private void Write(string picture = "public virtual Image Picture { get; set; }")
        => File.WriteAllText(Models, Usings + $$"""
            using System.Collections.Generic;

            namespace N
            {
                [SitecoreType(TemplateId = "{{Id(1)}}")]
                public class Card
                {
                    {{picture}}

                    public virtual Tile Tile { get; set; }

                    public virtual IEnumerable<Tile> Tiles { get; set; }
                }

                [SitecoreType(TemplateId = "{{Id(2)}}")]
                public class Tile
                {
                    public virtual string Title { get; set; }
                }
            }
            """);

    private MappingFile Map()
        => new("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), _catalog, []).Models);

    private MigrationStatus Status() => MigrationPlanner.GetStatus(CodeScanner.ScanFolder(_folder), Map());

    private ConversionResult Convert(params string[] models)
    {
        _mapping ??= Map();
        return ModelConverter.Convert(_folder, _mapping, _catalog, models);
    }
}
