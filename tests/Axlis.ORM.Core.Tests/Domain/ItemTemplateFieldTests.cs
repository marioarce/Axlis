namespace Axlis.ORM.Core.Tests;

/// <summary>Tests for <see cref="ItemTemplateField"/>.</summary>
public class ItemTemplateFieldTests
{
    /// <summary>Both constructors give the same field, apart from the JSON value.</summary>
    [Fact]
    public void Constructor_WithoutJson_SetsTheSameValues()
    {
        var target = new Item("t", "/sitecore/content/Target", "Target", null, 1, false, null, null, null, null);
        string?[] ids = ["a", "b"];

        var field = new ItemTemplateField(
            "id", "name", "raw", "TextField", true, 1.5, 2L, "description", "extension", "keywords", 3, 4, 5,
            "src", "title", "linkType", "text", "target", 6, ids, [target], "targetId", target, false, false);
        var withJson = new ItemTemplateField(
            "id", "name", "raw", null, "TextField", true, 1.5, 2L, "description", "extension", "keywords", 3, 4, 5,
            "src", "title", "linkType", "text", "target", 6, ids, field.TargetItems, "targetId", target, false, false);

        foreach (var property in typeof(ItemTemplateField).GetProperties())
        {
            Assert.Equal(property.GetValue(withJson), property.GetValue(field));
        }

        Assert.Equal(("raw", 3, 4, 5), (field.StringValue, field.Height, field.Width, field.Size));
        Assert.Equal(("src", "title", "text", "target"), (field.Src, field.Title, field.Text, field.Target));
    }
}
