using System.Reflection;
using Axlis.ORM.Attributes;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.Tests.Model;

/// <summary>Tests for model classes whose properties have plain .NET types.</summary>
[Collection("Lazy loader")]
public sealed class NativePropertyTests : IDisposable
{
    /// <inheritdoc/>
    public void Dispose() => ExtendedItem.Reset();

    // Existing projects often do not use nullable annotations.
#nullable disable
    private interface IStyle
    {
        string Tag { get; }
    }

    private interface ICallToAction
    {
        string Label { get; }

        string Css { get; set; }
    }

    private interface IBanner
    {
        string Title { get; }

        bool IsActive { get; }

        IStyle TitleTag { get; }

        IEnumerable<ICallToAction> Links { get; }

        ICallToAction MainLink { get; }

        string Theme { get; set; }

        int Columns { get; set; }
    }

    private sealed class Style : ExtendedItem, IStyle
    {
        public string Tag => GetField<TextField>("Tag");
    }

    private sealed class CallToAction : ExtendedItem, ICallToAction
    {
        public string Label => GetField<TextField>("Label");

        public string Css
        {
            get => TryGetOverride(out string value) ? value : GetField<TextField>("Css");
            set => SetOverride(value);
        }
    }

    [SitecoreTemplate("{11111111-1111-1111-1111-111111111111}")]
    private sealed class Banner : ExtendedItem, IBanner
    {
        public Banner() { }

        public Banner(Item item) : base(item) { }

        public override string Id => base.Id ?? "banner";

        [SitecoreField("Title", FieldId = "{22222222-2222-2222-2222-222222222222}")]
        public string Title => GetField<TextField>("Title");

        [SitecoreField("IsActive")]
        public bool IsActive => GetField<BooleanField>("IsActive");

        [SitecoreField("TitleTag")]
        public IStyle TitleTag => GetField<ItemReferenceField>("TitleTag").AsItem<Style>();

        [SitecoreField("Links")]
        public IEnumerable<ICallToAction> Links => GetField<MultilistField>("Links").As<CallToAction>();

        [SitecoreField("MainLink")]
        public ICallToAction MainLink => GetField<ItemReferenceField>("MainLink").AsItem<CallToAction>();

        [SitecoreField("Theme")]
        public string Theme
        {
            get => TryGetOverride(out string value) ? value : GetField<TextField>("Theme");
            set => SetOverride(value);
        }

        [SitecoreField("Columns")]
        public int Columns
        {
            get => TryGetOverride(out int value) ? value : GetField<IntegerField>("Columns");
            set => SetOverride(value);
        }

        public T Read<T>(string name) where T : BaseField => GetField<T>(name);
    }
#nullable restore

    private sealed class Loader(Item item) : IItemLazyLoader
    {
        public Item? LoadItem(string idOrPath) => item;
    }

    private static Item MakeItem(string name, params ItemTemplateField[] fields)
        => new(name, $"/sitecore/content/{name}", name, null, 1, false, null, null, [.. fields], null);

    /// <summary>A banner item that references one link item from both of its reference fields.</summary>
    private static Item MakeItemWithLinks()
    {
        var link = MakeItem("link", Text("Label", "Read more"), Text("Css", "old"));
        return MakeItem(
            "banner",
            new ItemTemplateField("MainLink", "MainLink", null, "LookupField", targetItem: link),
            new ItemTemplateField("Links", "Links", null, "MultilistField", targetItems: [link, link]));
    }

    private static ItemTemplateField Text(string name, string value) => new(name, name, value, "TextField");

    /// <summary>A converted class works through its old interface, and callers see the types they had.</summary>
    [Fact]
    public void ConvertedClass_WorksThroughItsInterface()
    {
        var style = MakeItem("style", Text("Tag", "h2"));
        var link = MakeItem("link", Text("Label", "Read more"));
        IBanner banner = new Banner(MakeItem(
            "banner",
            Text("Title", "Hello"),
            Text("IsActive", "1"),
            new ItemTemplateField("TitleTag", "TitleTag", null, "LookupField", targetItem: style),
            new ItemTemplateField("Links", "Links", null, "MultilistField", targetItems: [link])));

        Assert.Equal(5, banner.Title.Length);
        Assert.True(banner.IsActive);
        Assert.Equal("h2", banner.TitleTag.Tag);
        Assert.Equal(["Read more"], banner.Links.Select(cta => cta.Label));
        Assert.Equal("fallback", banner.Theme ?? "fallback");
        Assert.Equal(0, banner.Columns);
    }

    /// <summary>An override changes one object. The item and other objects of the item stay the same.</summary>
    [Fact]
    public void Override_StaysInOneObject()
    {
        var item = MakeItem("banner", Text("Theme", "light"), Text("Columns", "2"));
        IBanner changed = new Banner(item);
        IBanner other = new Banner(item);

        changed.Theme = "dark";
        changed.Columns = 4;

        Assert.Equal(("dark", 4), (changed.Theme, changed.Columns));
        Assert.Equal(("light", 2), (other.Theme, other.Columns));
        Assert.Equal("light", item.Fields!.First().FieldValue);
    }

    /// <summary>A property can be set to <c>null</c>, which is not the same as not set.</summary>
    [Fact]
    public void Override_CanBeNull()
    {
        IBanner banner = new Banner(MakeItem("banner", Text("Theme", "light")));

        banner.Theme = null!;

        Assert.Null(banner.Theme);
    }

    /// <summary>The first field read loads the item. A value that was set before must stay.</summary>
    [Fact]
    public void Override_StaysWhenTheItemIsLoaded()
    {
        ExtendedItem.Initialize(new Loader(MakeItem("banner", Text("Title", "Loaded"), Text("Theme", "light"))));
        IBanner banner = new Banner();

        banner.Theme = "dark";

        Assert.Equal("Loaded", banner.Title);
        Assert.Equal("dark", banner.Theme);
    }

    /// <summary>A value that is set on a referenced model is there on the next read.</summary>
    [Fact]
    public void Override_StaysInReferencedModels()
    {
        IBanner banner = new Banner(MakeItemWithLinks());

        banner.MainLink.Css = "main";
        foreach (var link in banner.Links)
        {
            link.Css = "new";
        }

        Assert.Equal("main", banner.MainLink.Css);
        Assert.Equal(["new", "new"], banner.Links.Select(link => link.Css));
    }

    /// <summary>Two models of one item have their own referenced models.</summary>
    [Fact]
    public void ReferencedModels_AreNotSharedBetweenModels()
    {
        var item = MakeItemWithLinks();
        IBanner changed = new Banner(item);
        IBanner other = new Banner(item);

        changed.MainLink.Css = "new";
        changed.Links.First().Css = "new";

        Assert.Equal("old", other.MainLink.Css);
        Assert.Equal("old", other.Links.First().Css);
    }

    /// <summary>New fields on the item give new referenced models.</summary>
    [Fact]
    public void ReferencedModels_AreNewAfterSetFields()
    {
        var item = MakeItemWithLinks();
        IBanner banner = new Banner(item);
        var link = banner.MainLink;
        var links = banner.Links;
        link.Css = "new";

        item.SetFields([.. MakeItemWithLinks().Fields!]);

        Assert.NotSame(link, banner.MainLink);
        Assert.NotSame(links, banner.Links);
        Assert.Equal("old", banner.MainLink.Css);
    }

    /// <summary>Each model class gets its own object for the same reference.</summary>
    [Fact]
    public void ReferencedModels_AreKeptForEachClass()
    {
        var banner = new Banner(MakeItemWithLinks());
        var one = banner.Read<ItemReferenceField>("MainLink");
        var many = banner.Read<MultilistField>("Links");

        Assert.Same(one.AsItem<Style>(), one.AsItem<Style>());
        Assert.NotNull(one.AsItem<CallToAction>());
        Assert.Same(many.As<Style>(), many.As<Style>());
        Assert.Equal(2, many.As<CallToAction>().Count);
    }

    /// <summary>Threads that read a reference at the same time get the same models.</summary>
    [Fact]
    public void ReferencedModels_AreTheSameForAllThreads()
    {
        for (var round = 0; round < 200; round++)
        {
            IBanner banner = new Banner(MakeItemWithLinks());
            var one = new ICallToAction[8];
            var many = new IEnumerable<ICallToAction>[8];

            Parallel.For(0, one.Length, index =>
            {
                one[index] = banner.MainLink;
                many[index] = banner.Links;
            });

            Assert.All(one, link => Assert.Same(one[0], link));
            Assert.All(many, links => Assert.Same(many[0], links));
        }
    }

    /// <summary>Repeated reads return one object for each name and field class, whatever the case of the name.</summary>
    [Fact]
    public void GetField_KeepsTheFieldObject()
    {
        var banner = new Banner(MakeItem("banner", Text("Title", "Hello")));

        var first = banner.Read<TextField>("Title");

        Assert.Same(first, banner.Read<TextField>("TITLE"));
        Assert.NotSame((object)first, banner.Read<BooleanField>("Title"));
        Assert.NotSame(first, banner.Read<TextField>("Other"));
    }

    /// <summary>New fields on the item replace the kept field objects.</summary>
    [Fact]
    public void GetField_SeesReplacedFields()
    {
        var item = MakeItem("banner", Text("Title", "Old"));
        var banner = new Banner(item);
        Assert.Equal("Old", banner.Title);

        item.SetFields([Text("Title", "New")]);
        Assert.Equal("New", banner.Title);

        banner.SetInnerItem(MakeItem("other", Text("Title", "Other")));
        Assert.Equal("Other", banner.Title);
    }

    /// <summary>A field object that was made before the item had fields is not kept after it.</summary>
    [Fact]
    public void GetField_SeesTheFieldsOfALoadedItem()
    {
        var banner = new Banner();
        Assert.Null(banner.Title);

        banner.SetInnerItem(MakeItem("banner", Text("Title", "Loaded")));

        Assert.Equal("Loaded", banner.Title);
    }

    /// <summary>Threads that read a new object at the same time get the same field object.</summary>
    [Fact]
    public void GetField_GivesAllThreadsTheSameObject()
    {
        for (var round = 0; round < 200; round++)
        {
            var banner = new Banner(MakeItem("banner", Text("Title", "Hello")));
            var found = new TextField[8];

            Parallel.For(0, found.Length, index => found[index] = banner.Read<TextField>("Title"));

            Assert.All(found, field => Assert.Same(found[0], field));
        }
    }

    /// <summary>The field ID can be read from the attribute, and is optional.</summary>
    [Fact]
    public void SitecoreField_HasAnOptionalId()
    {
        static SitecoreFieldAttribute Get(string property)
            => typeof(Banner).GetProperty(property)!.GetCustomAttribute<SitecoreFieldAttribute>()!;

        Assert.Equal("{22222222-2222-2222-2222-222222222222}", Get("Title").FieldId);
        Assert.Null(Get("Links").FieldId);
    }
}
