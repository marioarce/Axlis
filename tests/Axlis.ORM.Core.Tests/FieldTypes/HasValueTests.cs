using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.Tests.FieldTypes;

/// <summary>Tests for <c>HasValue</c>: whether a field gives a value that can be used.</summary>
public sealed class HasValueTests
{
    private const string LinkXml = """<link linktype="internal" id="{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}" />""";

    /// <summary>A text field has a value when it has text. Any text is one.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Hello", true)]
    public void Text(string? stored, bool expected)
        => Assert.Equal(expected, new TextField(Field(stored)).HasValue);

    /// <summary>A checkbox always has a value, as it is checked or not.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("yes")]
    public void Checkbox(string? stored)
        => Assert.True(new BooleanField(Field(stored)).HasValue);

    /// <summary>A number has a value when the text is a number.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("12", true)]
    [InlineData("twelve", false)]
    public void Numbers(string stored, bool expected)
    {
        Assert.Equal(expected, new IntegerField(Field(stored)).HasValue);
        Assert.Equal(expected, new NumberField(Field(stored)).HasValue);
    }

    /// <summary>A date has a value when there is a date.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("20261230T120000Z", true)]
    [InlineData("tomorrow", false)]
    public void Date(string stored, bool expected)
        => Assert.Equal(expected, new DateField(Field(stored)).HasValue);

    /// <summary>An image and a file have a value when the source found the address of the media.</summary>
    [Theory]
    [InlineData("", null, false)]
    [InlineData("<image mediaid=\"{1}\" />", "/-/media/a.png", true)]
    [InlineData("<image />", null, false)]
    public void Media(string stored, string? src, bool expected)
    {
        var field = new ItemTemplateField("1", "Media", stored, "ImageField", src: src);

        Assert.Equal(expected, new ImageField(field).HasValue);
        Assert.Equal(expected, new FileField(field).HasValue);
    }

    /// <summary>A reference has a value when the source found a target.</summary>
    [Theory]
    [InlineData("", null, false)]
    [InlineData("{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}", "{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}", true)]
    [InlineData("not an ID", null, false)]
    public void Reference(string stored, string? targetId, bool expected)
    {
        var field = new ItemTemplateField("1", "Reference", stored, "LookupField", targetId: targetId);

        Assert.Equal(expected, new ItemReferenceField(field).HasValue);
    }

    /// <summary>A list of items has a value when the source found at least one.</summary>
    [Theory]
    [InlineData("", null, false)]
    [InlineData("{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}", "{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}", true)]
    [InlineData("not an ID", null, false)]
    public void List(string stored, string? targetId, bool expected)
    {
        var field = new ItemTemplateField("1", "List", stored, "MultilistField", targetIds: targetId == null ? [] : [targetId]);

        Assert.Equal(expected, new MultilistField(field).HasValue);
    }

    /// <summary>A name value list has a value when it has text.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("a=1", true)]
    [InlineData("word", true)]
    public void NameValueList(string stored, bool expected)
        => Assert.Equal(expected, new NameValueListField(Field(stored)).HasValue);

    /// <summary>
    /// A link has a value when it has an address. The sources give the address apart from the stored text, and an
    /// empty one when there is none. The stored XML is not an address.
    /// </summary>
    [Theory]
    [InlineData("", null, null, false)]
    [InlineData(LinkXml, "/about", "internal", true)]
    [InlineData(LinkXml, "", "internal", false)]
    [InlineData(LinkXml, null, "internal", false)]
    [InlineData(" " + LinkXml, null, null, false)]
    [InlineData("", "", "external", false)]
    [InlineData("/about", null, null, true)]
    [InlineData("#team", "#team", "anchor", true)]
    public void Link(string stored, string? address, string? linkType, bool expected)
    {
        var field = new ItemTemplateField(
            "1", "Link", stored, "LinkField", false, false,
            () => new ItemFieldValues { ResolvedValue = address, LinkType = linkType });

        Assert.Equal(expected, new HyperlinkField(field).HasValue);
    }

    private static ItemTemplateField Field(string? stored) => new("1", "Field", stored, "TextField");
}
