using System.Text;
using Axlis.Migration.Catalog;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>Tests for the output of <c>Export-TemplateCatalog.ps1</c>.</summary>
public sealed class PowerShellExportTests : IDisposable
{
    // The output of the script for SampleItems.All. It was recorded outside Sitecore, with stand-ins for the
    // Sitecore items and commands. Replace it when the script changes.
    private const string RecordedOutput = """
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
                  "id": "00000000-0000-0000-0000-000000000022",
                  "name": "Target",
                  "type": "General Link with Search",
                  "section": "Content",
                  "shared": true,
                  "unversioned": false
                },
                {
                  "id": "00000000-0000-0000-0000-000000000023",
                  "name": "Alt",
                  "type": "Single-Line Text",
                  "section": "Content",
                  "shared": false,
                  "unversioned": true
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
                  "id": "00000000-0000-0000-0000-000000000012",
                  "name": "Título",
                  "type": "Single-Line Text",
                  "section": "Meta: data",
                  "shared": false,
                  "unversioned": false
                },
                {
                  "id": "00000000-0000-0000-0000-000000000013",
                  "name": "Old",
                  "type": "text",
                  "section": "Meta: data",
                  "shared": true,
                  "unversioned": true
                }
              ]
            }
          ]
        }
        """;

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

    /// <inheritdoc/>
    public void Dispose() => File.Delete(_path);

    /// <summary>The output gives the same file as the serialized items, also when Windows saved it.</summary>
    [Theory]
    [InlineData("\n", false)]
    [InlineData("\r\n", true)]
    public void Load_RecordedOutput_GivesTheSameFileAsSerializedItems(string lineEnding, bool byteOrderMark)
    {
        File.WriteAllText(_path, RecordedOutput.ReplaceLineEndings(lineEnding), new UTF8Encoding(byteOrderMark));

        var catalog = TemplateCatalog.Load(_path);

        Assert.Equal(SerializedItemsSourceTests.ExpectedJson.ReplaceLineEndings("\n"), catalog.ToJson());
    }
}
