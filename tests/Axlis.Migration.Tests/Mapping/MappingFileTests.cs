using Axlis.Migration.Mapping;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Mapping;

/// <summary>Tests for the text of the mapping file.</summary>
public sealed class MappingFileTests
{
    private const string Text = """
        {
          "version": 1,
          "source": "src",
          "catalog": "templates.json",
          "models": [
            {
              "model": "N.Banner",
              "templateId": "00000000-0000-0000-0000-000000000001",
              "template": "/sitecore/templates/Banner",
              "state": "matched",
              "reason": "The code has the ID of the template."
            },
            {
              "model": "N.List<T>",
              "state": "suggested",
              "reason": "2 templates have this name.",
              "candidates": [
                {
                  "templateId": "00000000-0000-0000-0000-000000000002",
                  "template": "/sitecore/templates/Café",
                  "fields": 3,
                  "properties": 4
                }
              ]
            },
            {
              "model": "N.Old",
              "state": "skipped"
            }
          ]
        }

        """;

    /// <summary>Reading and writing changes nothing, so a run without news leaves no change in source control.</summary>
    [Fact]
    public void AFileKeepsItsText()
    {
        var text = Text.Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Equal(text, MappingFile.Parse(text).ToJson());
    }

    /// <summary>The order of the models does not depend on the order in which they were found.</summary>
    [Fact]
    public void ModelsAreSorted()
    {
        var file = new MappingFile("src", "templates.json", new[] { "b", "a", "B" }
            .Select(name => new MappedModel { Model = name, State = MappingState.Skipped }));

        Assert.Equal(["B", "a", "b"], file.Models.Select(model => model.Model));
    }

    /// <summary>A decision replaces the entry with its reason and candidates.</summary>
    [Fact]
    public void ADecisionReplacesTheEntry()
    {
        var file = MappingFile.Parse(Text).Confirm("N.List<T>", Template(5, "List")).Skip("N.Banner").Skip("N.New");

        Assert.Equal(
            [("N.Banner", MappingState.Skipped), ("N.List<T>", MappingState.Confirmed), ("N.New", MappingState.Skipped), ("N.Old", MappingState.Skipped)],
            file.Models.Select(model => (model.Model, model.State)));
        Assert.Equal(Id(5), file.Models[1].TemplateId);
        Assert.Empty(file.Models[1].Candidates);
        Assert.Null(file.Models[1].Reason);
    }

    /// <summary>People edit this file and merge it, so a mistake is named with its entry.</summary>
    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "has version 2")]
    [InlineData("\"version\": 1,", "", "has no version")]
    [InlineData("\"source\": \"src\",", "", "has no source")]
    [InlineData("\"catalog\": \"templates.json\",", "", "has no catalog")]
    [InlineData("N.Old", "N.Banner", "'N.Banner' is listed twice")]
    [InlineData("\"model\": \"N.Old\",", "", "an entry without a model")]
    [InlineData("\"skipped\"", "\"done\"", "'N.Old' has the state 'done'")]
    [InlineData("\"00000000-0000-0000-0000-000000000001\"", "\"abc\"", "'N.Banner' has the templateId 'abc'")]
    [InlineData("\"templateId\": \"00000000-0000-0000-0000-000000000001\",", "", "'N.Banner' is matched, but has no templateId")]
    [InlineData("\"template\": \"/sitecore/templates/Banner\",", "", "'N.Banner' is matched, but has no template.")]
    [InlineData("\"template\": \"/sitecore/templates/Café\",", "", "'N.List<T>' has a candidate without a template")]
    [InlineData("\"reason\"", "\"raeson\"", "raeson")]
    [InlineData("{\n  \"version\"", "<<<<<<<", "is not valid")]
    public void AMistakeIsNamed(string text, string replacement, string message)
    {
        var json = Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains(text, json, StringComparison.Ordinal);

        var exception = Assert.Throws<MappingFormatException>(() => MappingFile.Parse(json.Replace(text, replacement, StringComparison.Ordinal)));

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }
}
