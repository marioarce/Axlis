using Axlis.ORM.SitecoreApi.Rules;

namespace Axlis.ORM.SitecoreApi.Tests;

/// <summary>Tests for link addresses and for the values of fields.</summary>
public sealed class ValueRulesTests
{
    /// <summary>The address depends on the link type.</summary>
    [Theory]
    [InlineData("internal", null, null, "/en/about")]
    [InlineData("internal", "a=1", null, "/en/about?a=1")]
    [InlineData("internal", "?a=1", "#team", "/en/about?a=1#team")]
    [InlineData("INTERNAL", "", "team", "/en/about#team")]
    [InlineData("media", "a=1", "team", "/en/about")]
    [InlineData("external", "a=1", "team", "https://example.com/?b=2")]
    [InlineData("mailto", null, null, "https://example.com/?b=2")]
    [InlineData("javascript", null, null, "https://example.com/?b=2")]
    [InlineData("", null, null, "https://example.com/?b=2")]
    [InlineData(null, null, null, "https://example.com/?b=2")]
    [InlineData("anchor", null, "#team", "#team")]
    public void Address_DependsOnTheLinkType(string? type, string? query, string? anchor, string expected)
        => Assert.Equal(expected, LinkAddress.Build(type, "https://example.com/?b=2", query, anchor, () => "/en/about"));

    /// <summary>A link that leads nowhere has an empty address, never <c>null</c>.</summary>
    [Theory]
    [InlineData("internal")]
    [InlineData("media")]
    [InlineData("external")]
    [InlineData("anchor")]
    [InlineData(null)]
    public void Address_WithoutTarget_IsEmpty(string? type)
        => Assert.Equal("", LinkAddress.Build(type, null, type == "internal" ? "a=1" : null, type == "internal" ? "team" : null, () => null));

    /// <summary>An address that already has a query gets the rest with an ampersand.</summary>
    [Fact]
    public void Address_WithQuery_IsExtended()
        => Assert.Equal("/about?sc_lang=en&a=1", LinkAddress.Build("internal", null, "&a=1", null, () => "/about?sc_lang=en"));

    /// <summary>Only links with a target look for it.</summary>
    [Theory]
    [InlineData("external")]
    [InlineData("anchor")]
    public void Address_WithoutNeed_ReadsNoTarget(string type)
        => LinkAddress.Build(type, "/x", null, "a", () => throw new InvalidOperationException());

    /// <summary>IDs have dashes and no braces.</summary>
    [Fact]
    public void Id_HasOneFormat()
        => Assert.Equal("110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9", Values.Id(new Guid("{110d559f-dea5-42ea-9c1c-8a5df7e70ef9}")));

    /// <summary>An ID is recognized in every GUID format.</summary>
    [Theory]
    [InlineData("{110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9}")]
    [InlineData("110d559f-dea5-42ea-9c1c-8a5df7e70ef9")]
    [InlineData("110D559FDEA542EA9C1C8A5DF7E70EF9")]
    [InlineData(" 110D559FDEA542EA9C1C8A5DF7E70EF9 ")]
    public void ParseId_AcceptsEveryFormat(string text)
        => Assert.Equal(new Guid("110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9"), Values.ParseId(text));

    /// <summary>Everything else is a path.</summary>
    [Theory]
    [InlineData("/sitecore/content/home")]
    [InlineData("/sitecore/110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9")]
    [InlineData("")]
    [InlineData(null)]
    public void ParseId_LeavesPathsAlone(string? text) => Assert.Null(Values.ParseId(text));

    /// <summary>Sizes are whole numbers, with or without a unit.</summary>
    [Theory]
    [InlineData("300", 300)]
    [InlineData(" 300px ", 300)]
    [InlineData("50%", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Pixels_ReadsWholeNumbers(string? text, int? expected) => Assert.Equal(expected, Values.Pixels(text));

    /// <summary>A size that is missing or too large is left out.</summary>
    [Theory]
    [InlineData(0L, null)]
    [InlineData(1024L, 1024)]
    [InlineData(3_000_000_000L, null)]
    public void FileSize_LeavesOutWhatDoesNotFit(long bytes, int? expected) => Assert.Equal(expected, Values.FileSize(bytes));
}
