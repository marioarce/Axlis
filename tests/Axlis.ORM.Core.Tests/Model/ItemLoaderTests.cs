namespace Axlis.ORM.Core.Tests.Model;

/// <summary>
/// Tests for items with their own loader. They use no shared state, so they need no collection and no
/// <c>Reset</c>, and run in parallel with every other test.
/// </summary>
public sealed class ItemLoaderTests
{
    /// <summary>Two items with different loaders load from their own one.</summary>
    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData("c")]
    public void Axes_UseTheLoaderOfTheItem(string name)
    {
        var other = Attach(MakeItem("other"), "elsewhere");
        var item = Attach(MakeItem("home"), name);

        Assert.Equal($"parent from {name}", new ExtendedItem(item).Axes.Parent?.Name);
        Assert.Equal("parent from elsewhere", new ExtendedItem(other).Axes.Parent?.Name);
        Assert.Equal($"parent from {name}", new AxesAdapter(item).Parent?.Name);
    }

    /// <summary>A loader that is given to the adapter is used, whatever the item has.</summary>
    [Fact]
    public void AxesAdapter_WithLoader_UsesThatOne()
    {
        var item = Attach(MakeItem("home"), "item");

        Assert.Equal("parent from adapter", new AxesAdapter(item, new NamedLoader("adapter")).Parent?.Name);
    }

    /// <summary>Everything that was fetched with an item gets the loader, also through a cycle.</summary>
    [Fact]
    public void AttachLoader_CoversTheWholeGraph()
    {
        var target = MakeItem("target");
        var listed = MakeItem("listed");
        var fields = new List<ItemTemplateField>
        {
            new("F1", "Link", null, "ItemField", targetItem: target),
            new("F2", "List", null, "MultilistField", targetItems: [listed])
        };
        var child = MakeItem("child");
        var parent = MakeItem("parent");
        var item = new Item("home", "/home", "home", null, 1, true, null, parent, fields, [child]);
        child.SetParent(item);
        target.SetParent(child);
        var loader = new NamedLoader("x");

        ItemGraph.AttachLoader(item, loader);

        Assert.All([item, parent, child, target, listed], i => Assert.Same(loader, i.Loader));
    }

    /// <summary>An item keeps its first loader, and so does everything that is reached only through it.</summary>
    [Fact]
    public void AttachLoader_StopsAtAnItemWithALoader()
    {
        var behind = MakeItem("behind");
        var first = Attach(MakeItem("parent"), "first");
        first.SetParent(behind);
        var item = MakeItem("home");
        item.SetParent(first);

        Attach(item, "second");

        Assert.Equal("first", ((NamedLoader)first.Loader!).Name);
        Assert.Equal("second", ((NamedLoader)item.Loader!).Name);
        Assert.Null(behind.Loader);
    }

    /// <summary>Large graphs work, both wide and deep. Recursion would end the process on the deep one.</summary>
    [Theory]
    [InlineData(1_000)]
    [InlineData(100_000)]
    public void AttachLoader_LargeGraph(int count)
    {
        var children = Enumerable.Range(0, count).Select(i => MakeItem($"c{i}")).ToList();
        var item = new Item("home", "/home", "home", null, 1, true, null, null, null, children);
        var ancestors = new List<Item> { item };
        for (var i = 0; i < count; i++)
        {
            var parent = MakeItem($"p{i}");
            ancestors[^1].SetParent(parent);
            ancestors.Add(parent);
        }

        Attach(item, "x");

        Assert.All(children.Concat(ancestors), i => Assert.NotNull(i.Loader));
    }

    /// <summary>Fields are found in any letter case. A field that does not exist gives nothing.</summary>
    [Fact]
    public void FindField_IgnoresLetterCase()
    {
        var item = MakeItem("home");
        Assert.Null(item.FindField("Title"));

        item.SetFields([new ItemTemplateField("F1", "Title", "Hello", "TextField")]);

        Assert.Equal("Hello", item.FindField("tITLE")?.FieldValue);
        Assert.Null(item.FindField("Text"));
    }

    private static Item MakeItem(string id)
        => new(id, $"/sitecore/content/{id}", id, null, 1, false, null, null, null, null);

    private static Item Attach(Item item, string loader)
    {
        ItemGraph.AttachLoader(item, new NamedLoader(loader));
        return item;
    }

    private sealed class NamedLoader(string name) : IItemLazyLoader
    {
        public string Name { get; } = name;

        public Item? LoadItem(string idOrPath)
        {
            var item = MakeItem(idOrPath);
            item.SetParent(new Item("P", "/sitecore/content", $"parent from {Name}", null, 1, true, null, null, null, null));
            return item;
        }
    }
}
