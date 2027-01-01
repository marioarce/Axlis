using System.Collections.Concurrent;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.Tests.Model;

/// <summary>Tests for items and fields that are filled on demand, with a reader that keeps a list of its calls.</summary>
public sealed class ItemReaderTests
{
    private readonly FakeReader _reader = new("home");

    /// <summary>Making an item reads nothing that needs work.</summary>
    [Fact]
    public void NewItem_ReadsNothing()
    {
        var item = new Item(_reader);

        Assert.Equal(("home", "home", 1), (item.Id, item.Name, item.Version));
        Assert.True(item.IsFullyLoaded);
        Assert.True(item.AreChildrenLoaded);
        Assert.Null(item.Loader);
        Assert.Empty(_reader.Calls);
    }

    /// <summary>The reader can be asked for. An item that was made with its values has none.</summary>
    [Fact]
    public void Reader_IsTheOneOfTheItem()
    {
        var item = new Item(_reader);
        var made = new Item("id", "/home", "home", null, 1, false, null, null, null, null);

        Assert.Same(_reader, item.Reader);
        Assert.Null(made.Reader);
        Assert.Empty(_reader.Calls);
    }

    /// <summary>One property reads one field. Later reads, also from another model, read nothing.</summary>
    [Fact]
    public void Property_ReadsOneFieldOnce()
    {
        var item = new Item(_reader);
        var page = new Page(item);

        Assert.Equal("text of Title", page.Title.Value);
        Assert.Equal("text of Title", page.Title.Value);
        Assert.Same(page.Title.InnerField, new Page(item).Title.InnerField);
        Assert.Same(page.Title.InnerField, ((IBaseItem)page).GetField("TITLE"));

        Assert.Equal(["FindField Title"], _reader.Calls);
    }

    /// <summary>A field that does not exist is empty, and is asked for once.</summary>
    [Fact]
    public void Property_WithoutField_IsEmpty()
    {
        var item = new Item(_reader);

        Assert.Null(new Page(item).Missing.Value);
        Assert.Null(new Page(item).Missing.Value);

        Assert.Null(((IBaseItem)new Page(item)).GetField(null!));
        Assert.Equal(["FindField Missing"], _reader.Calls);
    }

    /// <summary>Every part is read once and kept, also when it is <c>null</c>.</summary>
    [Fact]
    public void Parts_AreReadOnce()
    {
        var item = new Item(_reader);

        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("Home page", item.DisplayName);
            Assert.Equal("/sitecore/content/home", item.Path);
            Assert.Equal("/en/home", item.Url);
            Assert.True(item.HasChildren);
            Assert.Null(item.Template);
            Assert.Equal(["Title", "Links"], item.Fields!.Select(field => field.FieldName));
        }

        Assert.Same(item.Parent, item.Parent);
        Assert.Same(item.Children, item.Children);
        Assert.Equal(_reader.Calls.Distinct().Order(), _reader.Calls.Order());
        Assert.Equal(8, _reader.Calls.Length);
    }

    /// <summary>Reading the list of all fields does not replace the field objects that a model already has.</summary>
    [Fact]
    public void Fields_KeepTheObjectsThatWereRead()
    {
        var item = new Item(_reader);
        var page = new Page(item);
        var title = page.Title;

        Assert.Same(title.InnerField, item.Fields!.First());
        Assert.Same(title, page.Title);
        Assert.Same(item.Fields!.Last(), page.Links.InnerField);
        Assert.Equal(["FindField Title", "ReadFields"], _reader.Calls);
    }

    /// <summary>Axes get the relatives from the reader and never use a loader.</summary>
    [Fact]
    public void Axes_UseTheReader()
    {
        var axes = new AxesAdapter(new Item(_reader), new FailingLoader());

        Assert.Equal("parent of home", axes.Parent?.Name);
        Assert.Equal(["child 1 of home", "child 2 of home"], axes.Children!.Select(child => child.Name));
        Assert.Equal("parent of parent of home", axes.Parent!.Axes.Parent?.Name);
    }

    /// <summary>What is set wins over the reader, whether it is set before or after the first read.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Setters_WinOverTheReader(bool readFirst)
    {
        var item = new Item(_reader);
        if (readFirst)
        {
            _ = (item.Parent, item.Template, item.Children, item.Fields, item.FindField("Title"));
        }

        var page = new Page(item);
        var before = page.Title.Value;
        var template = new ItemTemplate("T", "Page");
        item.SetParent(null);
        item.SetTemplate(template);
        item.SetChildrenData([]);
        item.SetFields([new ItemTemplateField("F", "Title", "set", "TextField")]);

        Assert.Equal("text of Title", before);
        Assert.Null(item.Parent);
        Assert.Same(template, item.Template);
        Assert.Empty(item.Children!);
        Assert.Equal("set", page.Title.Value);
        Assert.Equal("set", item.Fields!.Single().FieldValue);
    }

    /// <summary>Giving a loader to a graph stops at an item with a reader and reads nothing.</summary>
    [Fact]
    public void AttachLoader_SkipsItemsWithAReader()
    {
        var filled = new Item(_reader);
        var reads = 0;
        var fields = new List<ItemTemplateField>
        {
            new("F1", "Link", null, "LookupField", targetItem: filled),
            new("F2", "Later", null, "LookupField", false, false, readTargetItem: () => { reads++; return filled; })
        };
        var item = new Item("I", "/i", "i", null, 1, true, null, filled, fields, [filled]);

        ItemGraph.AttachLoader(item, new FailingLoader());
        ItemGraph.AttachLoader(filled, new FailingLoader());

        Assert.NotNull(item.Loader);
        Assert.Null(filled.Loader);
        Assert.Equal(0, reads);
        Assert.Empty(_reader.Calls);
    }

    /// <summary>Several threads that read the same parts at the same time get the same objects.</summary>
    [Fact]
    public async Task ManyThreads_GetTheSameObjects()
    {
        const int Threads = 20;
        for (var round = 0; round < 20; round++)
        {
            var item = new Item(new FakeReader("home"));
            var page = new Page(item);
            using var start = new Barrier(Threads);

            var results = await Task.WhenAll(Enumerable.Range(0, Threads).Select(_ => Task.Factory.StartNew(
                () =>
                {
                    start.SignalAndWait();
                    return new object?[]
                    {
                        page.Title, page.Title.InnerField, item.Parent, item.Children, item.Fields,
                        page.Links.InnerField.TargetItems, page.Links.InnerField.TargetIds
                    };
                },
                TaskCreationOptions.LongRunning)));

            for (var part = 0; part < results[0].Length; part++)
            {
                Assert.Single(results.Select(result => result[part]).Distinct(ReferenceEqualityComparer.Instance));
            }
        }
    }

    /// <summary>The IDs of a list do not load its items. The items do not load anything twice.</summary>
    [Fact]
    public void Multilist_IdsLoadNoItems()
    {
        var page = new Page(new Item(_reader));

        Assert.False(page.Links.IsEmpty);
        Assert.Equal(["A", "B"], page.Links.Ids);
        Assert.Equal(["FindField Links", "values of Links"], _reader.Calls);

        Assert.Equal(["A"], page.Links.As<Page>().Select(link => link.Name));
        Assert.Same(page.Links.As<Page>()[0], page.Links.As<Page>()[0]);
        Assert.Equal(["FindField Links", "values of Links", "items of Links"], _reader.Calls);
    }

    /// <summary>A target that does not exist is looked for once.</summary>
    [Fact]
    public void MissingTargets_AreReadOnce()
    {
        var calls = new List<string>();
        var field = new ItemTemplateField(
            "F", "Link", "raw", "Droplink", false, false,
            () => { calls.Add("values"); return null!; },
            () => { calls.Add("item"); return null; },
            () => { calls.Add("items"); return null!; });
        var reference = new ItemReferenceField(field);

        for (var i = 0; i < 3; i++)
        {
            Assert.True(reference.IsEmpty);
            Assert.Null(reference.Value);
            Assert.Null(reference.AsItem<Page>());
            Assert.Null(field.TargetItem);
            Assert.Null(field.TargetItems);
        }

        Assert.Equal(["values", "item", "items"], calls);
    }

    /// <summary>The raw text and the type of a field need none of its functions.</summary>
    [Fact]
    public void Field_RawParts_ReadNothing()
    {
        var field = new ItemTemplateField(
            "F", "Body", "raw", "Rich Text", shared: true, unversioned: false,
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException());

        Assert.Equal(("raw", "Rich Text", true, false), (field.FieldValue, field.FieldType, field.Shared, field.Unversioned));
        Assert.Equal("raw", new TextField(field).RawValue);
        Assert.Throws<InvalidOperationException>(() => field.Src);
    }

    /// <summary>The text for the reader replaces the raw text in the value, and an empty one does too.</summary>
    [Theory]
    [InlineData(null, "raw")]
    [InlineData("resolved", "resolved")]
    [InlineData("", "")]
    public void TextField_UsesTheResolvedText(string? resolved, string expected)
    {
        var field = new TextField(new ItemTemplateField(
            "F", "Body", "raw", "Rich Text", false, false, () => new ItemFieldValues { ResolvedValue = resolved }));

        Assert.Equal(expected, field.Value);
        Assert.Equal("raw", field.RawValue);
    }

    /// <summary>A link has all the parts that the source gives.</summary>
    [Fact]
    public void HyperlinkField_HasAllParts()
    {
        var field = new HyperlinkField(new ItemTemplateField(
            "F", "Link", "<link />", "General Link", false, false, () => new ItemFieldValues
            {
                ResolvedValue = "/en/about?a=1#team",
                LinkType = "internal",
                Text = "About",
                Title = "About us",
                Target = "_blank",
                Anchor = "team",
                CssClass = "button",
                QueryString = "a=1"
            }));

        var value = field.Value!;
        Assert.Equal(("/en/about?a=1#team", "internal", "About", "About us"), (value.Href, value.Linktype, value.Text, value.Title));
        Assert.Equal(("team", "button", "a=1", "_blank"), (value.Anchor, value.Class, value.Querystring, value.Target));
        Assert.Equal("<link />", field.RawValue);
    }

    /// <summary>A link without an address has an empty one, not the raw text.</summary>
    [Fact]
    public void HyperlinkField_WithoutAddress_IsNotTheRawText()
    {
        var field = new HyperlinkField(new ItemTemplateField(
            "F", "Link", "<link />", "General Link", false, false,
            () => new ItemFieldValues { ResolvedValue = "", LinkType = "internal" }));

        Assert.Equal("", field.Value!.Href);
    }

    /// <summary>A failed read is not kept, so the next one can succeed.</summary>
    [Fact]
    public void FailedRead_IsTriedAgain()
    {
        var item = new Item(_reader);
        _reader.Fails = true;
        Assert.Throws<InvalidOperationException>(() => item.Parent);
        Assert.Throws<InvalidOperationException>(() => item.FindField("Title"));

        _reader.Fails = false;

        Assert.NotNull(item.Parent);
        Assert.NotNull(item.FindField("Title"));
    }

    private sealed class Page : ExtendedItem
    {
        public Page() { }

        public Page(Item item) : base(item) { }

        public TextField Title => GetField<TextField>("Title");

        public TextField Missing => GetField<TextField>("Missing");

        public MultilistField Links => GetField<MultilistField>("Links");
    }

    private sealed class FailingLoader : IItemLazyLoader
    {
        public Item? LoadItem(string idOrPath) => throw new InvalidOperationException("No loader may be used.");
    }

    private sealed class FakeReader(string name) : IItemReader
    {
        private readonly ConcurrentQueue<string> _calls = new();

        public string[] Calls => _calls.ToArray();

        public bool Fails { get; set; }

        public string Id => Name;

        public string Name { get; } = name;

        public int Version => 1;

        public string? DisplayName => Record("DisplayName", "Home page");

        public string? Path => Record("Path", $"/sitecore/content/{Name}");

        public string? Url => Record("Url", $"/en/{Name}");

        public bool HasChildren => Record("HasChildren", true);

        public IItemTemplate? Template => Record<IItemTemplate?>("Template", null);

        public ItemTemplateField? FindField(string name)
            => Record($"FindField {name}", BuildFields().FirstOrDefault(
                field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)));

        public IReadOnlyList<ItemTemplateField> ReadFields() => Record("ReadFields", BuildFields());

        public Item? ReadParent() => Record("ReadParent", new Item(new FakeReader($"parent of {Name}")));

        public IReadOnlyList<Item> ReadChildren()
            => Record("ReadChildren", new[] { 1, 2 }.Select(i => new Item(new FakeReader($"child {i} of {Name}"))).ToList());

        private List<ItemTemplateField> BuildFields() =>
        [
            new("F1", "Title", "text of Title", "Single-Line Text", false, false),
            new("F2", "Links", "A|B", "Multilist", false, false,
                () => Record("values of Links", new ItemFieldValues { TargetIds = ["A", "B"] }),
                readTargetItems: () => Record("items of Links", new List<Item> { new(new FakeReader("A")) }))
        ];

        private T Record<T>(string call, T result)
        {
            _calls.Enqueue(call);
            return Fails ? throw new InvalidOperationException("Unavailable") : result;
        }
    }
}
