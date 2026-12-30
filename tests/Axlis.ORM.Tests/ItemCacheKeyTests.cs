using Axlis.ORM.Caching;

namespace Axlis.ORM.Tests;

/// <summary>Tests for the text keys that are sent to the cache provider.</summary>
public sealed class ItemCacheKeyTests
{
    private const string Id = "110D559F-DEA5-42EA-9C1C-8A5DF7E70EF9";
    private const string Path = "/sitecore/content/home";

    /// <summary>Any part that differs gives a different key.</summary>
    [Fact]
    public void ToString_AnyPartDiffers_GivesDifferentKeys()
    {
        var key = ItemCacheKey.Create(Path, "en", ItemShape.Full);
        var keys = new[]
        {
            key,
            key with { Shape = ItemShape.Flat },
            key with { Source = "other" },
            key with { Database = "web" },
            key with { Site = "web" },
            key with { Language = "es-CR" },
            key with { Version = 2 },
            key.ForAlias("/sitecore/content"),
            key.ForAlias(Id)
        };

        Assert.Equal(keys.Length, keys.Select(k => k.ToString()).Distinct().Count());
    }

    /// <summary>Text that looks like a separator cannot move content from one part to another.</summary>
    [Fact]
    public void ToString_PartsContainSeparators_GivesDifferentKeys()
    {
        var key = ItemCacheKey.Create(Path, "en", ItemShape.Full);
        var probe = (key with { Database = "a", Site = "b" }).ToString();
        var database = (key with { Database = "a|1:b", Site = string.Empty }).ToString();
        var site = (key with { Database = string.Empty, Site = "a|1:b" }).ToString();

        Assert.Equal(3, new[] { probe, database, site }.Distinct().Count());
    }

    /// <summary>Letter case makes no difference, because Sitecore ignores it in all parts.</summary>
    [Fact]
    public void Keys_IgnoreLetterCase()
    {
        var key = ItemCacheKey.Create(Path, "da-DK", ItemShape.Full) with { Source = "Other", Database = "Web", Site = "Main" };
        var same = ItemCacheKey.Create(Path.ToUpperInvariant(), "da-dk", ItemShape.Full) with { Source = "other", Database = "web", Site = "main" };

        Assert.Equal(key, same);
        Assert.Equal(key.GetHashCode(), same.GetHashCode());
        Assert.Equal(key.ToString(), same.ToString());
    }

    /// <summary>The key of an alias differs from the original only in the ID or path.</summary>
    [Fact]
    public void ForAlias_KeepsAllOtherParts()
    {
        var key = ItemCacheKey.Create(Path, "en", ItemShape.Flat) with
        {
            Source = "other", Database = "web", Site = "main", Language = "da", Version = 3
        };

        var expected = ItemCacheKey.Create(Id, "en", ItemShape.Flat) with
        {
            Source = "other", Database = "web", Site = "main", Language = "da", Version = 3
        };

        Assert.Equal(expected, key.ForAlias(Id));
    }
}
