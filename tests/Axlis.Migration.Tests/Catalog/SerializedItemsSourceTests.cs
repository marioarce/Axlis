using Axlis.Migration.Catalog;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>Tests for <see cref="SerializedItemsSource"/>.</summary>
public sealed class SerializedItemsSourceTests : IDisposable
{
    /// <summary>The catalog of <see cref="SampleItems.All"/>, whatever the source.</summary>
    internal const string ExpectedJson = """
        {
          "schemaVersion": 1,
          "templates": [
            {
              "id": "00000000-0000-0000-0000-000000000020",
              "name": "Banner",
              "path": "/sitecore/templates/Project/Sample/Banner",
              "baseTemplateIds": [
                "00000000-0000-0000-0000-000000000010",
                "00000000-0000-0000-0000-000000000009"
              ],
              "fields": [
                {
                  "id": "00000000-0000-0000-0000-000000000023",
                  "name": "Alt",
                  "type": "Single-Line Text",
                  "section": "Content",
                  "shared": false,
                  "unversioned": true
                },
                {
                  "id": "00000000-0000-0000-0000-000000000022",
                  "name": "Target",
                  "type": "General Link with Search",
                  "section": "Content",
                  "shared": true,
                  "unversioned": false
                },
                {
                  "id": "00000000-0000-0000-0000-000000000025",
                  "name": "Count",
                  "type": "Integer",
                  "section": "Extra",
                  "shared": false,
                  "unversioned": false
                }
              ]
            },
            {
              "id": "00000000-0000-0000-0000-000000000010",
              "name": "Page-Base",
              "path": "/sitecore/templates/Project/Sample/Page-Base",
              "baseTemplateIds": [],
              "fields": [
                {
                  "id": "00000000-0000-0000-0000-000000000013",
                  "name": "Old",
                  "type": "",
                  "section": "Meta: data",
                  "shared": true,
                  "unversioned": true
                },
                {
                  "id": "00000000-0000-0000-0000-000000000012",
                  "name": "Título",
                  "type": "Single-Line Text",
                  "section": "Meta: data",
                  "shared": false,
                  "unversioned": false
                }
              ]
            }
          ]
        }

        """;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"items-{Guid.NewGuid():N}");

    /// <summary>Creates the folder of the test.</summary>
    public SerializedItemsSourceTests() => Directory.CreateDirectory(_folder);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The same templates give the same file from each format, with either kind of line ending.</summary>
    [Theory]
    [InlineData("Unicorn", "\n")]
    [InlineData("Unicorn", "\r\n")]
    [InlineData("Sitecore CLI", "\n")]
    [InlineData("Sitecore CLI", "\r\n")]
    [InlineData("TDS", "\n")]
    [InlineData("TDS", "\r\n")]
    public async Task ReadAsync_GivesTheSameFileForEachFormat(string format, string lineEnding)
    {
        var (extension, write) = Format(format);
        SampleItems.Write(_folder, extension, item => write(item).ReplaceLineEndings(lineEnding));

        var catalog = await ReadAsync();

        Assert.Equal(ExpectedJson.ReplaceLineEndings("\n"), catalog.ToJson());
    }

    /// <summary>Other YAML files, such as a build pipeline, are left out.</summary>
    [Fact]
    public async Task ReadAsync_LeavesOutOtherFiles()
    {
        File.WriteAllText(Path.Combine(_folder, "pipeline.yml"), "trigger: none\nsteps:\n- script: build\n");
        File.WriteAllText(Path.Combine(_folder, "document.yml"), "---\ntitle: Notes\n");
        File.WriteAllText(Path.Combine(_folder, "empty.yml"), string.Empty);
        File.WriteAllText(Path.Combine(_folder, "Sample.module.json"), "{}");

        Assert.Empty((await ReadAsync()).Templates);
    }

    /// <summary>A project can serialize one field of a template that it does not own.</summary>
    [Fact]
    public async Task ReadAsync_LeavesOutFieldsOfTemplatesThatAreNotInTheFolder()
    {
        SampleItems.Write(_folder, ".yml", SampleItems.SitecoreCli, SampleItems.All.Where(item => item.Name == "Alt"));

        Assert.Empty((await ReadAsync()).Templates);
    }

    /// <summary>The parent IDs decide where a field belongs, also when its path is out of date.</summary>
    [Fact]
    public async Task ReadAsync_FieldWithAnOldPath_StaysInItsTemplate()
    {
        SampleItems.Write(_folder, ".yml", SampleItems.SitecoreCli, SampleItems.All.Select(
            item => item.Name == "Count" ? item with { Path = "/sitecore/templates/Project/Sample/OldName/Extra/Count" } : item));

        var catalog = await ReadAsync();

        Assert.Equal(ExpectedJson.ReplaceLineEndings("\n"), catalog.ToJson());
    }

    /// <summary>A text block can start with spaces, have empty lines, and give its indent as a number.</summary>
    [Theory]
    [InlineData("Unicorn", "|")]
    [InlineData("Sitecore CLI", "|")]
    [InlineData("Sitecore CLI", "|2")]
    [InlineData("Sitecore CLI", "|2-")]
    public async Task ReadAsync_TextBlockThatStartsWithSpaces_IsRead(string format, string marker)
    {
        var (extension, write) = Format(format);
        SampleItems.Write(_folder, extension, item => write(item).Replace("|\n", marker + "\n", StringComparison.Ordinal), SampleItems.All.Select(
            item => item.Name == "Target"
                ? item with { SharedFields = [SampleItems.Source("  indented first\n\nsecond: x\n   third"), .. item.SharedFields.Skip(1)] }
                : item));

        var catalog = await ReadAsync();

        Assert.Equal(ExpectedJson.ReplaceLineEndings("\n"), catalog.ToJson());
    }

    /// <summary>A template without the section of one of its fields is not complete, so it is not accepted.</summary>
    [Fact]
    public async Task ReadAsync_MissingSection_NamesTheFieldAndTheFile()
    {
        SampleItems.Write(_folder, ".yml", SampleItems.Unicorn, SampleItems.All.Where(item => item.Name != "Extra"));

        var exception = await Assert.ThrowsAsync<CatalogFormatException>(ReadAsync);

        Assert.Contains("/sitecore/templates/Project/Sample/Banner/Extra/Count", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Count.yml", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A type that is only spaces is the same as no type.</summary>
    [Theory]
    [InlineData("Unicorn")]
    [InlineData("Sitecore CLI")]
    [InlineData("TDS")]
    public async Task ReadAsync_TypeOfOnlySpaces_IsEmpty(string format)
    {
        var (extension, write) = Format(format);
        SampleItems.Write(_folder, extension, write, SampleItems.All.Select(
            item => item.Name == "Old" ? item with { SharedFields = [SampleItems.Type("  "), .. item.SharedFields] } : item));

        var catalog = await ReadAsync();

        Assert.Equal(ExpectedJson.ReplaceLineEndings("\n"), catalog.ToJson());
    }

    /// <summary>The same item in two files is not accepted, for example after a project changed its tool.</summary>
    [Fact]
    public async Task ReadAsync_ItemInTwoFiles_NamesBothFiles()
    {
        SampleItems.Write(_folder, ".item", SampleItems.Tds);
        SampleItems.Write(_folder, ".yml", SampleItems.Unicorn);

        var exception = await Assert.ThrowsAsync<CatalogFormatException>(ReadAsync);

        Assert.Contains("Banner.item", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Banner.yml", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A base template that is not an ID is not accepted.</summary>
    [Fact]
    public async Task ReadAsync_BrokenBaseTemplate_NamesTheTemplate()
    {
        var baseTemplates = SampleItems.BaseTemplates() with { Value = "{no-id}" };
        SampleItems.Write(_folder, ".yml", SampleItems.Unicorn, SampleItems.All.Select(
            item => item.Name == "Banner" ? item with { SharedFields = [baseTemplates] } : item));

        var exception = await Assert.ThrowsAsync<CatalogFormatException>(ReadAsync);

        Assert.Contains("'/sitecore/templates/Project/Sample/Banner' in ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'{no-id}'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A file that cannot be read, such as one with a merge conflict, is named with the line.</summary>
    [Theory]
    [InlineData("a.yml", "---\nID: \"00000000-0000-0000-0000-000000000001\"\n<<<<<<< HEAD\n", "a.yml, line 3: ")]
    [InlineData("a.yml", "---\nID: \"x\"\nParent: \"00000000-0000-0000-0000-000000000001\"\n", "a.yml, line 2: ")]
    [InlineData("a.item", "<<<<<<< HEAD\n----item----\n", "a.item, line 1: ")]
    [InlineData("a.item", "----item----\nversion: 1\n<<<<<<< HEAD\n", "a.item, line 3: ")]
    public async Task ReadAsync_BrokenFile_NamesTheFileAndTheLine(string name, string content, string expected)
    {
        File.WriteAllText(Path.Combine(_folder, name), content);

        var exception = await Assert.ThrowsAsync<CatalogFormatException>(ReadAsync);

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A folder that does not exist is an error, not an empty catalog.</summary>
    [Fact]
    public async Task ReadAsync_MissingFolder_Throws()
        => await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => new SerializedItemsSource(Path.Combine(_folder, "missing")).ReadAsync());

    /// <summary>The reading can be stopped.</summary>
    [Fact]
    public async Task ReadAsync_Cancelled_Throws()
    {
        SampleItems.Write(_folder, ".yml", SampleItems.Unicorn);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new SerializedItemsSource(_folder).ReadAsync(new CancellationToken(canceled: true)));
    }

    private Task<TemplateCatalog> ReadAsync() => new SerializedItemsSource(_folder).ReadAsync();

    private static (string Extension, Func<SampleItem, string> Write) Format(string name) => name switch
    {
        "Unicorn" => (".yml", SampleItems.Unicorn),
        "Sitecore CLI" => (".yml", SampleItems.SitecoreCli),
        "TDS" => (".item", SampleItems.Tds),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
