using Axlis.ORM.Attributes;

namespace Axlis.ORM.Core.Tests.Model;

/// <summary>Tests for the rule that decides whether an item is of the template of a model class.</summary>
public sealed class IsOfTemplateTests
{
    private const string PageId = "{6D1CD897-1936-4A3A-A511-289A94C2A7B1}";
    private const string OtherId = "{A87A00B1-E6DB-45AB-8B54-636FEC3B5523}";

    /// <summary>The template or one of its base templates must be the one of the class, in any GUID format.</summary>
    [Theory]
    [InlineData(PageId, null, true)]
    [InlineData("6d1cd89719364a3aa511289a94c2a7b1", null, true)]
    [InlineData(OtherId, "6d1cd89719364a3aa511289a94c2a7b1", true)]
    [InlineData(OtherId, OtherId, false)]
    public void KnownTemplates_AreCompared(string templateId, string? baseId, bool expected)
    {
        var item = MakeItem(new ItemTemplate(templateId, "Test", () => baseId == null ? [] : [baseId]));

        Assert.Equal(expected, item.IsOfTemplate<Page>());
    }

    /// <summary>A class without a template ID accepts every item, and reads no base templates.</summary>
    [Fact]
    public void ClassWithoutTemplateId_AcceptsEveryItem()
    {
        var item = MakeItem(new ItemTemplate(OtherId, "Test", () => throw new InvalidOperationException("Not needed.")));

        Assert.True(item.IsOfTemplate<ExtendedItem>());
        Assert.True(item.IsOfTemplate<IExtendedItem>());
        Assert.True(item.IsOfTemplate<PageWithoutAttribute>());
        Assert.True(item.IsOfTemplate<PageByName>());
    }

    /// <summary>What nobody can tell counts as a match. Without an item there is none.</summary>
    [Fact]
    public void UnknownBaseTemplates_Match()
    {
        Assert.True(MakeItem(new ItemTemplate(OtherId, "Test")).IsOfTemplate<Page>());
        Assert.True(MakeItem(null).IsOfTemplate<Page>());
        Assert.False(new ExtendedItem().IsOfTemplate<Page>());
        Assert.False(((ExtendedItem?)null).IsOfTemplate<Page>());
    }

    /// <summary>The closest parent is never the item itself.</summary>
    [Fact]
    public void ClosestParent_StartsAtTheParent()
    {
        var root = MakeItem(new ItemTemplate(PageId, "Test"), "root");
        var folder = MakeItem(new ItemTemplate(OtherId, "Test", () => []), "folder", root);
        var page = MakeItem(new ItemTemplate(PageId, "Test"), "page", folder);

        Assert.Equal("root", page.Axes.ClosestParent<Page>()?.Name);
        Assert.Equal("folder", page.Axes.ClosestParent<ExtendedItem>()?.Name);
        Assert.Null(root.Axes.ClosestParent<Page>());
    }

    private static ExtendedItem MakeItem(ItemTemplate? template, string name = "item", ExtendedItem? parent = null)
        => new(new Item(name, $"/{name}", name, name, 1, false, template, parent?.RawInnerItem, null, null));

    [SitecoreTemplate(PageId)]
    private class Page : ExtendedItem;

    private sealed class PageWithoutAttribute : Page;

    [SitecoreTemplate("Sample Page")]
    private sealed class PageByName : ExtendedItem;
}
