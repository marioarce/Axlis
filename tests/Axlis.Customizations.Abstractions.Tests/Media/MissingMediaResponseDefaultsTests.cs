using Axlis.Customizations.Abstractions.Media;

namespace Axlis.Customizations.Abstractions.Tests.Media;

public class MissingMediaResponseDefaultsTests
{
    [Fact]
    public void StatusCode_IsNotFound()
    {
        Assert.Equal(404, MissingMediaResponseDefaults.StatusCode);
    }

    [Fact]
    public void ContentType_IsPlainText()
    {
        Assert.Equal("text/plain", MissingMediaResponseDefaults.ContentType);
    }

    [Fact]
    public void Body_IsNotFound()
    {
        Assert.Equal("Not Found", MissingMediaResponseDefaults.Body);
    }
}
