using Axlis.Cli;
using Axlis.Migration.Comparing;

namespace Axlis.Migration.Tests.Comparing;

/// <summary>Tests for the comparison of two snapshots.</summary>
public sealed class SnapshotComparerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-compare-").FullName;

    /// <summary>Two snapshots with the same content have no difference.</summary>
    [Fact]
    public void SameContent_HasNoDifference()
    {
        var properties = """
            "Title": { "value": "Hello" }, "Empty": { "value": null },
            "Image": { "object": { "Alt": { "value": "An image" } } },
            "Slides": { "list": [ { "object": { "Heading": { "value": "First" } } }, { "cut": true } ] },
            "Broken": { "error": "InvalidOperationException: no" }
            """;

        var result = Compare(Snapshot(Item("1", properties)), Snapshot(Item("1", properties)));

        Assert.False(result.HasDifferences);
        Assert.Equal((1, 1, 1, 1), (result.Models, result.EqualModels, result.Items, result.EqualItems));
        Assert.Equal((4, 1), (result.EqualValues, result.Cut));
        Assert.Equal("Broken", Assert.Single(result.SameErrors).Property);
    }

    /// <summary>Differences are found at every level, and say where they are.</summary>
    [Theory]
    [InlineData("""{ "value": "a" }""", """{ "value": "b" }""", "P", "\"a\"", "\"b\"")]
    [InlineData("""{ "value": "" }""", """{ "value": null }""", "P", "\"\"", "null")]
    [InlineData("""{ "object": { "Alt": { "value": "a" } } }""", """{ "object": { "Alt": { "value": "b" } } }""", "P.Alt", "\"a\"", "\"b\"")]
    [InlineData("""{ "object": { "Alt": { "value": "a" } } }""", """{ "object": {} }""", "P.Alt", "\"a\"", "no property")]
    [InlineData("""{ "list": [ { "value": "a" } ] }""", """{ "list": [ { "value": "b" } ] }""", "P[0]", "\"a\"", "\"b\"")]
    [InlineData("""{ "list": [] }""", """{ "list": [ { "value": "b" } ] }""", "P", "a list of 0", "a list of 1")]
    [InlineData("""{ "value": "a" }""", """{ "error": "Failed:\nhere" }""", "P", "\"a\"", "error: Failed:\\nhere")]
    [InlineData("""{ "error": "x" }""", """{ "error": "y" }""", "P", "error: x", "error: y")]
    [InlineData("""{ "object": {} }""", """{ "cut": true }""", "P", "an object", "cut")]
    public void Difference_SaysWhereItIs(string before, string after, string at, string was, string now)
    {
        var result = Compare(Snapshot(Item("1", $"\"P\": {before}")), Snapshot(Item("1", $"\"P\": {after}")));

        var difference = Assert.Single(result.Differences);
        Assert.Equal((at, was, now), (difference.At, difference.Before, difference.After));
        Assert.Equal(0, result.EqualModels);
    }

    /// <summary>C# allows two properties with names that differ only in case, so they are two properties.</summary>
    [Fact]
    public void NamesThatDifferInCase_AreTwoProperties()
    {
        const string Id = "\"Id\": { \"value\": \"1\" }";

        var result = Compare(
            Snapshot(Item("1", Id + ", \"ID\": { \"value\": \"2\" }")), Snapshot(Item("1", Id + ", \"ID\": { \"value\": \"3\" }")));

        Assert.Equal("ID", Assert.Single(result.Differences).Property);
    }

    /// <summary>A property that only the second file has is counted, and is no difference.</summary>
    [Fact]
    public void NewProperty_IsNoDifference()
    {
        var result = Compare(Snapshot(Item("1", "")), Snapshot(Item("1", "\"Axes\": { \"value\": \"x\" }")));

        Assert.False(result.HasDifferences);
        Assert.Equal(1, result.NewProperties);
    }

    /// <summary>Models, items and items that Glass Mapper does not return are listed.</summary>
    [Fact]
    public void Unmatched_IsListed()
    {
        var missing = """{ "id": "3", "path": "/3", "missing": true }""";
        var before = Snapshot(Model("N.A", Item("1", ""), Item("2", ""), missing), Model("N.Old"));
        var after = Snapshot(Model("N.A", Item("1", ""), missing), Model("N.New"));

        var result = Compare(before, after);

        Assert.True(result.HasDifferences);
        Assert.Equal([new UnmatchedEntry("N.A", "/2"), new UnmatchedEntry("N.Old", null)], result.OnlyBefore);
        Assert.Equal([new UnmatchedEntry("N.New", null)], result.OnlyAfter);
        Assert.Equal("/3", Assert.Single(result.NotReturned).ItemPath);
    }

    /// <summary>An item that Glass Mapper returns only once is a difference.</summary>
    [Fact]
    public void MissingOnce_IsADifference()
    {
        var result = Compare(Snapshot(Item("1", "")), Snapshot("""{ "id": "1", "path": "/1", "missing": true }"""));

        Assert.Equal("not returned", Assert.Single(result.Differences).After);
    }

    /// <summary>Snapshots of another database, language or site are not compared.</summary>
    [Fact]
    public void OtherSettings_StopTheComparison()
    {
        var before = Snapshot(Item("1", "\"P\": { \"value\": \"a\" }"));
        var after = before.Replace("\"web\"", "\"master\"", StringComparison.Ordinal).Replace("\"a\"", "\"b\"", StringComparison.Ordinal);

        var (exit, output, _) = Run(Write("before.json", before), Write("after.json", after));

        Assert.Equal(CommandLine.Failed, exit);
        Assert.Contains("database: 'web' before, 'master' after", output);
        Assert.DoesNotContain("Equal", output);
    }

    /// <summary>The report groups the differences, shows a few and counts the rest.</summary>
    [Fact]
    public void Report_GroupsAndShortens()
    {
        var start = new string('x', 300);
        string Items(string end) => string.Join(",", Enumerable.Range(1, 200).Select(number =>
            Item(number.ToString(System.Globalization.CultureInfo.InvariantCulture), $"\"P\": {{ \"value\": \"{start}{end}{start}\" }}")));

        var (exit, output, _) = Run(Write("before.json", Snapshot(Items("one"))), Write("after.json", Snapshot(Items("two"))));

        Assert.Equal(CommandLine.Failed, exit);
        Assert.Contains("Differences: 200", output);
        Assert.Contains("N.A.P: 200", output);
        Assert.Contains("and 197 more", output);
        Assert.Contains("before: ...xxx", output);
        Assert.Contains("onexxx", output);
        Assert.True(output.Length < 2000, output);
    }

    /// <summary>Without differences the exit code is 0, and the result is also there as JSON.</summary>
    [Fact]
    public void Json_AndExitCode()
    {
        var path = Write("same.json", Snapshot(Item("1", "")));

        var (exit, output, _) = Run(path, path, "--json");

        Assert.Equal(CommandLine.Success, exit);
        Assert.Contains("\"equalItems\": 1", output);
    }

    /// <summary>A file that is no snapshot gets a message that says where it is wrong.</summary>
    [Theory]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "no 'schemaVersion'")]
    [InlineData("""{ "schemaVersion": 2 }""", "reads version 1")]
    [InlineData("""{ "schemaVersion": 1 }""", "needs the list 'models'")]
    [InlineData("""{ "schemaVersion": 1, "models": [ {} ] }""", "'models[0]' needs the text 'model'")]
    [InlineData("""{ "schemaVersion": 1, "models": [] }""", "needs the text 'database'")]
    [InlineData("""{ "schemaVersion": 1, "models": [ { "model": "A", "items": [ { "id": "1", "path": "/" } ] } ] }""", "needs 'properties'")]
    [InlineData("""{ "schemaVersion": 1, "models": [ { "model": "A", "items": [ { "id": "1", "path": "/", "properties": { "P": {} } } ] } ] }""", "'models[0].items[0].properties.P' needs exactly one")]
    [InlineData("""{ "schemaVersion": 1, "models": [ { "model": "A", "items": [] }, { "model": "A", "items": [] } ] }""", "the model 'A' twice")]
    public void Invalid_GetsAClearMessage(string content, string message)
    {
        var path = Write("bad.json", content);

        var (exit, _, error) = Run(path, path);

        Assert.Equal(CommandLine.Failed, exit);
        Assert.Contains("bad.json: ", error);
        Assert.Contains(message, error);
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Item(string id, string properties) => $$"""{ "id": "{{id}}", "path": "/{{id}}", "properties": { {{properties}} } }""";

    private static string Model(string name, params string[] items) => $$"""{ "model": "{{name}}", "items": [ {{string.Join(",", items)}} ] }""";

    // A snapshot with these models, or with these items in one model.
    private static string Snapshot(params string[] entries)
    {
        var models = entries[0].StartsWith("{ \"model\"", StringComparison.Ordinal) ? string.Join(",", entries) : Model("N.A", entries);
        return $$"""{ "schemaVersion": 1, "database": "web", "language": "en", "site": "website", "models": [ {{models}} ] }""";
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, content);
        return path;
    }

    private ComparisonResult Compare(string before, string after)
        => SnapshotComparer.Compare(Write("before.json", before), Write("after.json", after));

    private static (int Exit, string Output, string Error) Run(string before, string after, params string[] options)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = CommandLine.Run(["migrate", "compare", before, after, .. options], output, error);
        return (exit, output.ToString(), error.ToString());
    }
}
