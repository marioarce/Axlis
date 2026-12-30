namespace Axlis.ORM.Core.Tests.Model;

/// <summary>Tests for <see cref="IAxes.Siblings"/>.</summary>
public sealed class SiblingsTests
{
    private const string ItemId = "11111111-aaaa-0000-0000-000000000001";

    /// <summary>The item is left out, whatever the format of its ID in the list of the parent.</summary>
    [Theory]
    [InlineData("11111111-aaaa-0000-0000-000000000001")]
    [InlineData("{11111111-AAAA-0000-0000-000000000001}")]
    [InlineData("11111111aaaa00000000000000000001")]
    public void Siblings_LeaveTheItemOut(string idInParent)
    {
        var item = MakeItem(ItemId, "item");
        item.SetParent(MakeItem("p", "parent", MakeItem("1", "first"), MakeItem(idInParent, "item"), MakeItem("2", "last")));

        Assert.Equal(["first", "last"], new ExtendedItem(item).Axes.Siblings?.Select(i => i.Name));
    }

    /// <summary>An only child has no siblings, and that is known.</summary>
    [Fact]
    public void Siblings_OfAnOnlyChild_AreEmpty()
    {
        var item = MakeItem(ItemId, "item");
        item.SetParent(MakeItem("p", "parent", item));

        Assert.Empty(new ExtendedItem(item).Axes.Siblings!);
    }

    /// <summary>Without a parent, the siblings are not known.</summary>
    [Fact]
    public void Siblings_WithoutParent_AreNull()
        => Assert.Null(new ExtendedItem(MakeItem(ItemId, "item")).Axes.Siblings);

    private static Item MakeItem(string id, string name, params Item[] children)
        => new(id, $"/{name}", name, null, 1, children.Length > 0, null, null, null, [.. children]);
}
