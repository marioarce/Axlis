namespace Axlis.Migration.Snapshot.Tests;

public class FileTests
{
    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    [Fact]
    public void Write_ThenRead_ThenWrite_GivesTheSameText()
    {
        var file = new SnapshotFile { Sitecore = "10.2.2", GlassMapper = "5.8.185.0", Database = "web", Language = "en", Site = "website" };
        var model = new SnapshotModel("Project.Banner", Id(9));
        model.Items.Add(new SnapshotItem(Id(2), null, null));
        model.Items.Add(new SnapshotItem(Id(1), "/a", new SortedDictionary<string, Node>(StringComparer.Ordinal)
        {
            ["Text"] = Node.Value("quote \" slash \\ line\r\n tab\t <b> é \ud83d\ude00 lone \ud800"),
            ["Empty"] = Node.Value(null),
            ["Object"] = Node.Object(new SortedDictionary<string, Node> { ["Alt"] = Node.Value("x") }),
            ["List"] = Node.List(new List<Node> { Node.Cut() }),
            ["None"] = Node.List(new List<Node>()),
            ["Broken"] = Node.Failed("Exception: no"),
        }));
        file.Models.Add(model);
        file.Models.Add(new SnapshotModel("Project.Abc", Id(8)));

        var text = SnapshotJson.Write(file);

        Assert.Equal(text, SnapshotJson.Write(SnapshotJson.Read(text)));
        Assert.True(text.IndexOf("Project.Abc", StringComparison.Ordinal) < text.IndexOf("Project.Banner", StringComparison.Ordinal));
        Assert.Contains("lone \\ud800", text);
        Assert.Contains("\"missing\": true", text);
        Assert.DoesNotContain("\r", text);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{ broken")]
    [InlineData("{ \"schemaVersion\": 2 }")]
    public void Read_WrongFile_Throws(string json) => Assert.Throws<FormatException>(() => SnapshotJson.Read(json));

    [Fact]
    public void ReadMapping_GivesTheModelsAndTheirTemplates()
    {
        var json = "\uFEFF{ \"version\": 1, \"models\": ["
            + "{ \"model\": \"B\", \"state\": \"unmatched\" },"
            + "{ \"model\": \"A\", \"templateId\": \"00000000-0000-0000-0000-000000000001\", \"state\": \"matched\" } ] }";

        var models = SnapshotJson.ReadMapping(json);

        Assert.Equal(new (string, Guid?)[] { ("A", Id(1)), ("B", null) }, models);
    }

    [Fact]
    public void Choose_TakesTheFullestAndTheEmptiest()
    {
        var items = new[] { (Id(1), 5), (Id(2), 0), (Id(3), 9), (Id(4), 3), (Id(5), 1), (Id(6), 7) };

        Assert.Equal(new[] { Id(2), Id(3), Id(5), Id(6) }, ItemChoice.Choose(items, 4));
        Assert.Equal(new[] { Id(2) }, ItemChoice.Choose(items, 1));
        Assert.Equal(6, ItemChoice.Choose(items, 20).Count);
    }
}
