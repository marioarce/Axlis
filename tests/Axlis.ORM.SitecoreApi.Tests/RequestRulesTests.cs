using Axlis.ORM.Services;
using Axlis.ORM.SitecoreApi.Rules;

namespace Axlis.ORM.SitecoreApi.Tests;

/// <summary>Tests for the parts of a request that come from the Sitecore context.</summary>
public sealed class RequestRulesTests
{
    private readonly FakeState _state = new();

    /// <summary>Parts that are not set, or are blank, get the current values.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyParts_GetTheCurrentValues(string? empty)
    {
        var resolved = RequestRules.Resolve(
            new ItemRequest("/a") { Database = empty, Language = empty, Site = empty, Shape = ItemShape.Flat }, _state);

        Assert.Equal(("/a", "web", "en", "website"), (resolved.IdOrPath, resolved.Database, resolved.Language, resolved.Site));
        Assert.Null(resolved.Version);
        Assert.Equal(ItemShape.Flat, resolved.Shape);
    }

    /// <summary>Parts of the request win, and get the name that Sitecore uses.</summary>
    [Fact]
    public void PartsOfTheRequest_Win()
    {
        var request = new ItemRequest("/a") { Database = " MASTER ", Language = "da-dk", Site = "Danish", Version = 2 };

        var resolved = RequestRules.Resolve(request, _state);

        Assert.Equal(("master", "da-DK", "danish", 2), (resolved.Database, resolved.Language, resolved.Site, resolved.Version));
    }

    /// <summary>A name that does not exist is an error that says which one.</summary>
    [Fact]
    public void UnknownNames_Throw()
    {
        Assert.Contains("database 'x1'", Error(new ItemRequest("/a") { Database = "x1" }));
        Assert.Contains("language 'x2'", Error(new ItemRequest("/a") { Language = "x2" }));
        Assert.Contains("site 'x3'", Error(new ItemRequest("/a") { Site = "x3" }));
        Assert.Contains("version 0", Error(new ItemRequest("/a") { Version = 0 }));

        string Error(ItemRequest request) => Assert.Throws<ArgumentException>(() => RequestRules.Resolve(request, _state)).Message;
    }

    /// <summary>Without a Sitecore context there is no silent choice of a database or language.</summary>
    [Fact]
    public void NoContext_NeedsDatabaseAndLanguage()
    {
        var nothing = new FakeState { Database = null, Language = null, Site = null };

        var database = Assert.Throws<InvalidOperationException>(() => RequestRules.Resolve(new ItemRequest("/a"), nothing));
        var language = Assert.Throws<InvalidOperationException>(
            () => RequestRules.Resolve(new ItemRequest("/a") { Database = "web" }, nothing));
        var resolved = RequestRules.Resolve(new ItemRequest("/a") { Database = "web", Language = "en" }, nothing);

        Assert.Contains("ItemRequest.Database", database.Message);
        Assert.Contains("ItemRequest.Language", language.Message);
        Assert.Null(resolved.Site);
    }

    private sealed class FakeState : ICurrentState
    {
        public string? Database { get; init; } = "web";

        public string? Language { get; init; } = "en";

        public string? Site { get; init; } = "website";

        public string? FindDatabase(string name) => Find(name, "web", "master");

        public string? FindLanguage(string name) => Find(name, "en", "da-DK");

        public string? FindSite(string name) => Find(name, "website", "danish");

        private static string? Find(string name, params string[] names)
            => names.FirstOrDefault(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase));
    }
}
