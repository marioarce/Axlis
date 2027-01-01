using Axlis.ORM.Core;

namespace Axlis.ORM.Core.Tests.Model;

/// <summary>An empty list of children says that there are none. <c>null</c> says that they were not fetched.</summary>
public class ChildlessItemTests
{
    private const string Path = "/sitecore/content/home";

    [Fact]
    public void EmptyList_IsKept()
    {
        var item = MakeItem(hasChildren: false, []);

        Assert.NotNull(item.Children);
        Assert.Empty(item.Children);
        Assert.Empty(new ExtendedItem(item).Axes.Children!);
        Assert.False(item.ChildrenData!.Loaded);
    }

    [Fact]
    public void NoList_StaysNull()
    {
        var item = MakeItem(hasChildren: false, children: null);

        Assert.Null(item.Children);
        Assert.Null(new ExtendedItem(item).Axes.Children);
    }

    [Fact]
    public void EmptyListThatIsSet_IsKept()
    {
        var item = MakeItem(hasChildren: false, children: null);

        item.SetChildrenData([]);

        Assert.Empty(item.Children!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyListOfAnItemWithChildren_IsLoaded(bool loadsChildren)
    {
        var item = MakeItem(hasChildren: true, []);
        var fetched = MakeItem(hasChildren: true, [MakeItem(hasChildren: false, [])]);
        item.SetLoader(loadsChildren ? new ChildrenLoader(fetched) : new Loader(fetched));

        var children = new ExtendedItem(item).Axes.Children;

        Assert.Single(children!);
    }

    private static Item MakeItem(bool hasChildren, List<Item>? children)
        => new("AAAA", Path, "Home", null, 1, hasChildren, null, null, null, children);

    private class Loader(Item item) : IItemLazyLoader
    {
        public Item? LoadItem(string idOrPath) => item;
    }

    private sealed class ChildrenLoader(Item item) : Loader(item), IItemChildrenLoader
    {
        public bool TryLoadRemainingChildren(Item item) => true;
    }
}
