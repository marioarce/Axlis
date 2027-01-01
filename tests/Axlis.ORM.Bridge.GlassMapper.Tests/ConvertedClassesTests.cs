using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Axlis.ORM.Core;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>Tests for <see cref="ConvertedClasses"/>.</summary>
public sealed class ConvertedClassesTests
{
    /// <summary>Only classes that the bridge can create are found, each once.</summary>
    [Fact]
    public void Find_ReturnsTheClassesThatCanBeCreated()
    {
        var assembly = typeof(Page).Assembly;

        var found = ConvertedClasses.Find([assembly, assembly, typeof(string).Assembly], new TestLog());

        Assert.Equal(
            [
                typeof(Article), typeof(GlassBridgeTests.WithGlassValues), typeof(LeftAttribute), typeof(Page), typeof(SharedA),
                typeof(SharedB), typeof(WrongIds),
            ],
            found);
    }

    /// <summary>The templates that Axlis brings are not classes of the site.</summary>
    [Fact]
    public void Find_SkipsTheClassesOfAxlis()
        => Assert.Empty(ConvertedClasses.Find([typeof(ExtendedItem).Assembly], new TestLog()));
}
