using System.Text.Json;
using Axlis.ORM.Core.FieldTypes;
using Axlis.ORM.Core.GraphQL;

namespace Axlis.ORM.Core.Tests;

/// <summary>Tests for link fields of GraphQL responses.</summary>
public sealed class LinkConversionTests
{
    private const string InternalXml = """<link linktype="internal" id="{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}" />""";
    private const string ExternalXml = """<link linktype="external" url="https://example.com/" />""";

    private const string InternalJson = """
        {
          "href": "/en/about?a=1#team", "text": "About", "anchor": "team", "linktype": "internal", "class": "button",
          "title": "About us", "target": "_blank", "querystring": "a=1", "id": "{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}"
        }
        """;

    private const string ExternalJson = """{ "href": "https://example.com/", "text": "Example", "linktype": "external" }""";

    /// <summary>An internal link has the address and all other parts, for both shapes of the object.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InternalLink_HasAllParts(bool nested)
    {
        var field = Convert(InternalXml, InternalJson, nested, linkType: "internal", text: "About");

        var value = field.Value!;
        Assert.Equal(("/en/about?a=1#team", "internal", "About", "About us"), (value.Href, value.Linktype, value.Text, value.Title));
        Assert.Equal(("team", "button", "a=1", "_blank"), (value.Anchor, value.Class, value.Querystring, value.Target));
        Assert.Equal(InternalXml, field.RawValue);
        Assert.NotNull(field.InnerField.JsonValue);
    }

    /// <summary>An external link has its address. Parts that are not in the response stay empty.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalLink_HasItsAddress(bool nested)
    {
        var field = Convert(ExternalXml, ExternalJson, nested);

        var value = field.Value!;
        Assert.Equal(("https://example.com/", "external", "Example"), (value.Href, value.Linktype, value.Text));
        Assert.Null(value.Anchor);
        Assert.Null(value.Class);
        Assert.Null(value.Title);
    }

    /// <summary>Without an address in the object, the value is the address only if it is not XML.</summary>
    [Theory]
    [InlineData(InternalXml, null, "")]
    [InlineData(" " + InternalXml, """{ "href": "" }""", "")]
    [InlineData(InternalXml, """{ "href": null }""", "")]
    [InlineData(InternalXml, "\"text\"", "")]
    [InlineData(InternalXml, "null", "")]
    [InlineData(null, null, "")]
    [InlineData("/en/about", null, "/en/about")]
    [InlineData("/en/about", """{ "value": {} }""", "/en/about")]
    public void LinkWithoutHref_NeverReturnsXml(string? value, string? json, string expected)
    {
        var field = Convert(value, json, linkType: "internal");

        Assert.Equal(expected, field.Value!.Href);
        Assert.Equal(value, field.RawValue);
    }

    /// <summary>A link that nobody filled in is empty.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("""{ "value": { "href": "" } }""")]
    public void EmptyLink_HasNoValue(string? json)
    {
        var field = Convert("", json);

        Assert.True(field.IsEmpty);
        Assert.Null(field.Value);
    }

    /// <summary>The item that a link points to is still there.</summary>
    [Fact]
    public void Link_KeepsItsTargetItem()
    {
        var data = new GraphQLFieldData
        {
            Typename = "LinkField", Id = "F", Name = "Link", Value = InternalXml,
            TargetItem = new GraphQLItemData { Id = "T", Name = "About", Path = "/about" }
        };

        var field = Convert(data);

        Assert.Equal("About", field.TargetItem?.Name);
        Assert.True(field.IsTargetItemLoaded);
    }

    private static HyperlinkField Convert(
        string? value,
        string? json,
        bool nested = false,
        string? linkType = null,
        string? text = null)
    {
        var jsonValue = nested ? $$"""{ "value": {{json}} }""" : json;
        return new HyperlinkField(Convert(new GraphQLFieldData
        {
            Typename = "LinkField",
            Id = "F",
            Name = "Link",
            Value = value,
            JsonValue = jsonValue == null ? null : JsonSerializer.Deserialize<JsonElement>(jsonValue),
            LinkType = linkType,
            Text = text
        }));
    }

    private static ItemTemplateField Convert(GraphQLFieldData field)
    {
        var data = new GraphQLItemData { Id = "I", Name = "Home", Path = "/home", Version = 1, Fields = [field] };
        return (ItemTemplateField)ItemConverter.ToItem(data)!.FindField("Link")!;
    }
}
