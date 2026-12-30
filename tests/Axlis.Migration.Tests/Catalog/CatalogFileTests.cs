using System.Text;
using Axlis.Migration.Catalog;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>Tests for the file of a <see cref="TemplateCatalog"/>.</summary>
public sealed class CatalogFileTests : IDisposable
{
    // The documented format. A change here is a change of the format.
    private const string BannerJson = """
        {
          "schemaVersion": 1,
          "templates": [
            {
              "id": "abcdef00-1111-1111-1111-111111111111",
              "name": "Banner",
              "path": "/sitecore/templates/Project/Sample/Banner",
              "baseTemplateIds": [
                "00000000-0000-0000-0000-000000000009",
                "00000000-0000-0000-0000-000000000008"
              ],
              "fields": [
                {
                  "id": "22222222-2222-2222-2222-222222222222",
                  "name": "Título & \"more\"",
                  "type": "Single-Line Text",
                  "section": "Content",
                  "shared": true,
                  "unversioned": false
                }
              ]
            },
            {
              "id": "00000000-0000-0000-0000-000000000001",
              "name": "Empty",
              "path": "/sitecore/templates/Project/Sample/Empty",
              "baseTemplateIds": [],
              "fields": []
            }
          ]
        }

        """;

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

    /// <inheritdoc/>
    public void Dispose() => File.Delete(_path);

    /// <summary>The file has the documented text, as UTF-8 without a byte order mark.</summary>
    [Fact]
    public void Save_WritesTheDocumentedFormat()
    {
        var expected = BannerJson.ReplaceLineEndings("\n");
        var catalog = new TemplateCatalog(
        [
            Template(1, "Empty"),
            new CatalogTemplate
            {
                Id = new Guid("{ABCDEF00-1111-1111-1111-111111111111}"),
                Name = "Banner",
                Path = "/sitecore/templates/Project/Sample/Banner",
                BaseTemplateIds = [Id(9), Id(8)],
                Fields =
                [
                    new CatalogField
                    {
                        Id = new Guid("22222222-2222-2222-2222-222222222222"),
                        Name = "Título & \"more\"",
                        Type = "Single-Line Text",
                        Section = "Content",
                        Shared = true,
                        Unversioned = false,
                    },
                ],
            },
        ]);

        catalog.Save(_path);

        Assert.Equal(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(_path));
    }

    /// <summary>Saving, loading and saving again gives the same bytes.</summary>
    [Fact]
    public void Save_AfterLoad_GivesTheSameBytes()
    {
        new TemplateCatalog([Template(2, "B", [Id(1)], Field(11, "One\r\n\u2028Two")), Template(1, "A")]).Save(_path);
        var first = File.ReadAllBytes(_path);

        TemplateCatalog.Load(_path).Save(_path);

        Assert.Equal(first, File.ReadAllBytes(_path));
    }

    /// <summary>The order in which a source returns templates and fields does not change the file.</summary>
    [Fact]
    public void ToJson_DoesNotDependOnTheOrderOfTheInput()
    {
        CatalogField[] fields =
        [
            Field(14, "Title", "Content"),
            Field(13, "title", "Content"),
            Field(12, "Title", "Content"),
            Field(11, "Zoom", "Appearance"),
        ];
        CatalogTemplate[] templates = [Template(3, "Same"), Template(2, "Same"), Template(4, "Banner", null, fields)];
        var catalog = new TemplateCatalog(templates);

        var reversed = new TemplateCatalog(
            [Template(4, "Banner", null, Enumerable.Reverse(fields).ToArray()), Template(2, "Same"), Template(3, "Same")]);

        Assert.Equal(catalog.ToJson(), reversed.ToJson());
        Assert.Equal([Id(4), Id(2), Id(3)], catalog.Templates.Select(template => template.Id));
        Assert.Equal([Id(11), Id(12), Id(14), Id(13)], catalog.Templates[0].Fields.Select(field => field.Id));
    }

    /// <summary>A file from another tool, with a byte order mark, other line endings and upper-case IDs, gives the same catalog.</summary>
    [Fact]
    public void Load_AcceptsOtherLayouts()
    {
        var text = BannerJson.ReplaceLineEndings("\r\n").Replace("abcdef00", "ABCDEF00", StringComparison.Ordinal);
        File.WriteAllText(_path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.Equal(BannerJson.ReplaceLineEndings("\n"), TemplateCatalog.Load(_path).ToJson());
    }

    /// <summary>An unknown version is named in the error, even if the rest of the file is unknown too.</summary>
    [Theory]
    [InlineData("""{ "schemaVersion": 2, "items": [] }""", "schemaVersion 2")]
    [InlineData("""{ "schemaVersion": "1", "templates": [] }""", "schemaVersion \"1\"")]
    [InlineData("""{ "templates": [] }""", "no schemaVersion")]
    [InlineData("[]", "no schemaVersion")]
    public void Parse_RejectsAnUnknownVersion(string json, string expected)
    {
        var exception = Assert.Throws<CatalogFormatException>(() => TemplateCatalog.Parse(json));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Content that would be lost or guessed is rejected.</summary>
    [Theory]
    [InlineData("", "not valid")]
    [InlineData("""{ "schemaVersion": 1 }""", "templates")]
    [InlineData("""{ "schemaVersion": 1, "templates": null }""", "no list of templates")]
    [InlineData("""{ "schemaVersion": 1, "templates": [null] }""", "empty entry")]
    [InlineData("""{ "schemaVersion": 1, "templates": [], "exportedOn": "today" }""", "exportedOn")]
    [InlineData("""{ "schemaVersion": 1, "templates": [{ "id": "x" }] }""", "$.templates[0].id")]
    public void Parse_RejectsInvalidContent(string json, string expected)
    {
        var exception = Assert.Throws<CatalogFormatException>(() => TemplateCatalog.Parse(json));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A missing property of a field is an error, not a default value.</summary>
    [Fact]
    public void Parse_RejectsAFieldWithoutAProperty()
    {
        var json = BannerJson.Replace("\"shared\": true,", string.Empty, StringComparison.Ordinal);

        var exception = Assert.Throws<CatalogFormatException>(() => TemplateCatalog.Parse(json));

        Assert.Contains("shared", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Some projects have fields for which Sitecore stores no type. They must not block the catalog.</summary>
    [Fact]
    public void Load_KeepsAnEmptyFieldType()
    {
        File.WriteAllText(_path, BannerJson.Replace("Single-Line Text", string.Empty, StringComparison.Ordinal));

        var catalog = TemplateCatalog.Load(_path);
        catalog.Save(_path);

        Assert.Equal(string.Empty, catalog.Templates[0].Fields[0].Type);
        Assert.Contains("\"type\": \"\"", File.ReadAllText(_path), StringComparison.Ordinal);
    }

    /// <summary>A type that is missing or blank is an error. Only an empty text says that there is none.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("\"type\": null,")]
    [InlineData("\"type\": \" \",")]
    public void Parse_RejectsAMissingFieldType(string type)
    {
        var json = BannerJson.Replace("\"type\": \"Single-Line Text\",", type, StringComparison.Ordinal);

        var exception = Assert.Throws<CatalogFormatException>(() => TemplateCatalog.Parse(json));

        Assert.Contains("type", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>The error of a file names the file.</summary>
    [Fact]
    public void Load_NamesTheFileInTheError()
    {
        File.WriteAllText(_path, "{}");

        var exception = Assert.Throws<CatalogFormatException>(() => TemplateCatalog.Load(_path));

        Assert.StartsWith(_path, exception.Message, StringComparison.Ordinal);
    }
}
