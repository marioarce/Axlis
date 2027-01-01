using Axlis.Cli;
using Axlis.Migration.Catalog;
using Axlis.Migration.Checking;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Field types of a project, and the known types that they behave like.</summary>
public sealed class FieldTypeAliasTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-field-types-").FullName;

    private readonly TemplateCatalog _catalog = new(
        [
            Template(1, "Card", fields: Field(101, "Title")),
            Template(2, "Page", fields: [Typed(102, "Cards", "My List"), Typed(103, "Main", "My Link"), Typed(104, "Other", "my link")]),
        ]);

    /// <summary>A list and a single value are read like the named type, in any letter case.</summary>
    [Fact]
    public void Alias_IsReadLikeTheKnownType()
    {
        var mapping = Prepare(new FieldTypeAlias("my list", "Treelist"), new FieldTypeAlias("My Link", "droplink"));

        var result = Convert(mapping, "N.Page");
        result.Save(_folder);

        Assert.Equal(ConversionState.Converted, Assert.Single(result.Models).State);
        Assert.Empty(result.UnknownFieldTypes);
        var text = Read();
        Assert.Contains("GetField<MultilistField>(\"Cards\").As<Card>()", text);
        Assert.Contains("GetField<ItemReferenceField>(\"Main\").AsItem<Card>()", text);
        Assert.DoesNotContain("GlassBridge", text);
        Assert.DoesNotContain(ModelChecker.Check(_folder, mapping, _catalog).Findings, finding => finding.Level == CheckLevel.Error);
    }

    /// <summary>The report names each unknown type once, and a later setting converts the calls.</summary>
    [Fact]
    public void UnknownTypes_AreNamedOnce_AndCanBeSetLater()
    {
        var mapping = Prepare();

        var result = Convert(mapping, "N.Page");
        result.Save(_folder);

        // A single value stays with Glass Mapper like a list, although its class is converted.
        var page = Assert.Single(result.Models);
        Assert.Equal(ConversionState.Converted, page.State);
        Assert.Contains("GlassBridge.Read<Card>", Read());
        Assert.Contains(page.Notes, note => note.Text.Contains("'Main'. Axlis.ORM does not know the type 'My Link'", StringComparison.Ordinal));
        Assert.Equal(
            [new UnknownFieldType("My Link", 2), new UnknownFieldType("My List", 1)],
            result.UnknownFieldTypes);

        var again = Convert(Prepare(write: false, new FieldTypeAlias("My List", "Treelist")), "N.Page");
        again.Save(_folder);

        Assert.Contains("As<Card>()", Read());
        Assert.Equal(new UnknownFieldType("My Link", 2), Assert.Single(again.UnknownFieldTypes));
    }

    /// <summary>'check' reads the field like the named type too.</summary>
    [Fact]
    public void Check_UsesTheAlias()
    {
        var mapping = Prepare(new FieldTypeAlias("My List", "Treelist"), new FieldTypeAlias("My Link", "Droplink"));
        Convert(mapping, "N.Page").Save(_folder);
        var wrong = Prepare(write: false, new FieldTypeAlias("My List", "Droplink"), new FieldTypeAlias("My Link", "Droplink"));

        var finding = Assert.Single(ModelChecker.Check(_folder, wrong, _catalog).Findings, found => found.Level == CheckLevel.Error);

        Assert.Contains("'MultilistField' does not fit the field 'Cards' of the type 'My List'", finding.Text);
    }

    /// <summary>A type that is not known is an error that names the known ones.</summary>
    [Theory]
    [InlineData("Tree List View", "Treelist")]
    [InlineData("", "Treelist")]
    public void UnknownLike_IsAnError(string like, string named)
    {
        var json = $$"""
            { "version": 1, "source": "src", "catalog": "templates.json", "models": [], "fieldTypes": [ { "type": "My List", "like": "{{like}}" } ] }
            """;

        var error = Assert.Throws<MappingFormatException>(() => MappingFile.Parse(json));

        if (like.Length > 0)
        {
            Assert.Contains(named, error.Message);
        }
    }

    /// <summary>The commands that write the mapping file keep the setting, and 'convert' prints the types.</summary>
    [Fact]
    public void Commands_KeepTheSetting_AndPrintTheTypes()
    {
        Prepare();
        _catalog.Save(Path.Combine(_folder, "templates.json"));
        var file = Path.Combine(_folder, "axlis-migration.json");
        var map = new[] { "migrate", "map", _folder, "--catalog", Path.Combine(_folder, "templates.json"), "--file", file };
        Run(map);
        var loaded = MappingFile.Load(file);
        new MappingFile(loaded.Source, loaded.Catalog, loaded.Models, fieldTypes: [new FieldTypeAlias("My List", "Treelist")]).Save(file);

        Run(map);
        Run("migrate", "map", "confirm", "N.Page", Id(2).ToString(), "--file", file);
        var output = Run("migrate", "convert", "N.Page", "--file", file);

        Assert.Contains("\"fieldTypes\"", File.ReadAllText(file));
        Assert.Contains("My Link: 2 fields", output);
        Assert.DoesNotContain("My List:", output);
        Assert.Contains("'fieldTypes'", output);
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = CommandLine.Run(args, output, error);
        Assert.True(code == CommandLine.Success, error.ToString());
        return output.ToString();
    }

    private static CatalogField Typed(int id, string name, string type) => new()
    {
        Id = Id(id),
        Name = name,
        Type = type,
        Section = "Content",
        Shared = false,
        Unversioned = false,
    };

    private MappingFile Prepare(params FieldTypeAlias[] aliases) => Prepare(write: true, aliases);

    // The card is converted first, so the values of the page have a class.
    private MappingFile Prepare(bool write, params FieldTypeAlias[] aliases)
    {
        if (write)
        {
            File.WriteAllText(Path.Combine(_folder, "Models.cs"), $$"""
                using System.Collections.Generic;
                using Glass.Mapper.Sc.Configuration.Attributes;

                namespace N
                {
                    [SitecoreType(TemplateId = "{{Id(1)}}")]
                    public class Card
                    {
                        public virtual string Title { get; set; }
                    }

                    [SitecoreType(TemplateId = "{{Id(2)}}")]
                    public class Page
                    {
                        public virtual IEnumerable<Card> Cards { get; set; }

                        public virtual Card Main { get; set; }

                        public virtual Card Other { get; set; }
                    }
                }
                """);
        }

        var models = ModelMapper.Map(CodeScanner.ScanFolder(_folder), _catalog, []).Models;
        var mapping = new MappingFile("src", "templates.json", models, fieldTypes: aliases);
        if (write)
        {
            Convert(mapping, "N.Card").Save(_folder);
            mapping = new MappingFile("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), _catalog, mapping.Models).Models, fieldTypes: aliases);
        }

        return mapping;
    }

    private string Read() => File.ReadAllText(Path.Combine(_folder, "Models.cs"));

    private ConversionResult Convert(MappingFile mapping, params string[] models)
        => ModelConverter.Convert(_folder, mapping, _catalog, models);
}
