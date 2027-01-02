using Axlis.ORM.Attributes;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.Tests.Model;

/// <summary>Tests for reading one model as a model of another class.</summary>
public sealed class AsModelTests
{
    private const string PageId = "{6D1CD897-1936-4A3A-A511-289A94C2A7B1}";
    private const string BaseId = "{A87A00B1-E6DB-45AB-8B54-636FEC3B5523}";
    private const string OtherId = "{1F0B5B0E-6C52-4E43-9A2C-2B1D6E0C9B77}";

    /// <summary>The same template gives a new model of the class, with the same inner item.</summary>
    [Fact]
    public void SameTemplate_GivesTheOtherModel()
    {
        var page = MakeModel(new ItemTemplate(PageId, "Test", () => []));

        var other = page.As<OtherPage>();

        Assert.NotNull(other);
        Assert.Same(page.RawInnerItem, other.RawInnerItem);
    }

    /// <summary>A class of a base template fits, and reads the fields of the item.</summary>
    [Fact]
    public void BaseTemplate_GivesTheOtherModel()
    {
        var page = MakeModel(new ItemTemplate(PageId, "Test", () => [BaseId]));

        var title = page.As<BaseTitle>();

        Assert.Equal("Hello", title?.Title);
    }

    /// <summary>A class of a template that the item does not have gives nothing.</summary>
    [Fact]
    public void AnotherTemplate_GivesNull()
    {
        var page = MakeModel(new ItemTemplate(PageId, "Test", () => [BaseId]));

        Assert.Null(page.As<Unrelated>());
    }

    /// <summary>A class without the attribute fits every item, also the interface of all models.</summary>
    [Fact]
    public void ClassWithoutAttribute_AlwaysFits()
    {
        var page = MakeModel(new ItemTemplate(PageId, "Test", () => throw new InvalidOperationException("Not needed.")));

        Assert.NotNull(page.As<Anything>());
        Assert.NotNull(page.As<ExtendedItem>());
        Assert.Same(page.RawInnerItem, Assert.IsType<ExtendedItem>(page.As<IExtendedItem>()).RawInnerItem);
    }

    /// <summary>Base templates that cannot be loaded give nothing.</summary>
    [Fact]
    public void BaseTemplatesThatCannotBeLoaded_GiveNull()
    {
        var page = MakeModel(new ItemTemplate(PageId, "Test"));
        var loader = new FailingLoader();
        page.RawInnerItem!.SetLoader(loader);

        Assert.Null(page.As<BaseTitle>());
        Assert.Equal(1, loader.BaseTemplateLoads);
        Assert.Equal(0, loader.ItemLoads);
    }

    /// <summary>A model without an inner item, and no model at all, give nothing.</summary>
    [Fact]
    public void WithoutAnItem_GivesNull()
    {
        Assert.Null(new ExtendedItem().As<Anything>());
        Assert.Null(((ExtendedItem?)null).As<Anything>());
    }

    /// <summary>The other model reads nothing again: not the item, its template or a field.</summary>
    [Fact]
    public void Item_IsNotReadTwice()
    {
        var reader = new CountingReader(new ItemTemplate(PageId, "Test", () => [BaseId]));
        var page = new BaseTitle();
        page.SetInnerItem(new Item(reader));
        Assert.Equal("Hello", page.Title);

        var other = page.As<BaseTitle>();

        Assert.Equal("Hello", other?.Title);
        Assert.Equal(1, reader.TemplateReads);
        Assert.Equal(1, reader.FieldReads);
    }

    private static ExtendedItem MakeModel(ItemTemplate template)
        => new(new Item("item", "/item", "item", "item", 1, false, template, null, [new ItemTemplateField("1", "Title", "Hello", "TextField")], null));

    [SitecoreTemplate(PageId)]
    private sealed class OtherPage : ExtendedItem;

    [SitecoreTemplate(BaseId)]
    private sealed class BaseTitle : ExtendedItem
    {
        public string Title => GetField<TextField>("Title").Value;
    }

    [SitecoreTemplate(OtherId)]
    private sealed class Unrelated : ExtendedItem;

    private sealed class Anything : ExtendedItem;

    private sealed class FailingLoader : IItemLazyLoader, IBaseTemplateLoader
    {
        public int ItemLoads { get; private set; }

        public int BaseTemplateLoads { get; private set; }

        public Item? LoadItem(string idOrPath)
        {
            ItemLoads++;
            return null;
        }

        public bool TryLoadBaseTemplates(IReadOnlyCollection<Item> items)
        {
            BaseTemplateLoads++;
            return false;
        }
    }

    private sealed class CountingReader(ItemTemplate template) : IItemReader
    {
        public int TemplateReads { get; private set; }

        public int FieldReads { get; private set; }

        public string Id => "item";

        public string Name => "item";

        public int Version => 1;

        public string? DisplayName => "item";

        public string? Path => "/item";

        public string? Url => null;

        public bool HasChildren => false;

        public IItemTemplate? Template
        {
            get
            {
                TemplateReads++;
                return template;
            }
        }

        public ItemTemplateField? FindField(string name)
        {
            FieldReads++;
            return new ItemTemplateField("1", name, "Hello", "TextField");
        }

        public IReadOnlyList<ItemTemplateField> ReadFields() => throw new InvalidOperationException("Not needed.");

        public Item? ReadParent() => null;

        public IReadOnlyList<Item> ReadChildren() => [];
    }
}
