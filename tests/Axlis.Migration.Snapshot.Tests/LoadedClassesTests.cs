namespace Axlis.Migration.Snapshot.Tests;

public class LoadedClassesTests
{
    private static readonly string[] Models = { "P.Before.Banner", "P.Before.Style", "P.Other" };

    private class Converted : Axlis.ORM.Core.ExtendedItem
    {
    }

    [Fact]
    public void Replace_GivesTheNamesToLookFor()
    {
        var classes = new LoadedClasses();

        var names = classes.Replace(Models, ".Before.", ".After.");

        Assert.Equal(new[] { "P.After.Banner", "P.After.Style", "P.Other" }, names);
        Assert.Equal("Replaced \".Before.\" with \".After.\" in 2 of 3 model names.", classes.Describe(true)[0]);
    }

    [Fact]
    public void Replace_TextThatIsInNoName_Throws()
        => Assert.Throws<InvalidOperationException>(() => new LoadedClasses().Replace(Models, ".Old.", ".New."));

    [Fact]
    public void Describe_ListsTheClassesAndCountsTheAxlisOnes()
    {
        var classes = new LoadedClasses();
        classes.Replace(Models, string.Empty, string.Empty);
        classes.Add("P.Banner", typeof(Converted));
        classes.Add("P.Style", typeof(string));

        var lines = classes.Describe(true);

        Assert.Equal("Axlis classes: 1 of 2 loaded classes.", lines[0]);
        Assert.StartsWith($"P.Banner: loaded {typeof(Converted).FullName} from Axlis.Migration.Snapshot.Tests", lines[1]);
        Assert.Equal(3, lines.Count);
    }

    [Fact]
    public void Describe_SecondRunWithoutAxlisClass_SaysSo()
    {
        var classes = new LoadedClasses();
        classes.Add("P.Style", typeof(string));

        Assert.Contains("No converted class was tested.", classes.Describe(true));
        Assert.DoesNotContain("No converted class was tested.", classes.Describe(false));
    }
}
