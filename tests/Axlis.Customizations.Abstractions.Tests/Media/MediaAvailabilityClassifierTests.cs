using Axlis.Customizations.Abstractions.Media;

namespace Axlis.Customizations.Abstractions.Tests.Media;

public class MediaAvailabilityClassifierTests
{
    [Theory]
    [InlineData(true, null, true, MediaAvailability.Available)]
    [InlineData(true, true, true, MediaAvailability.Available)]
    [InlineData(true, false, true, MediaAvailability.Available)]
    [InlineData(true, null, false, MediaAvailability.NoContent)]
    [InlineData(true, true, false, MediaAvailability.NoContent)]
    [InlineData(true, false, false, MediaAvailability.NoContent)]
    [InlineData(false, null, false, MediaAvailability.Unclassified)]
    [InlineData(false, null, true, MediaAvailability.Unclassified)]
    [InlineData(false, true, false, MediaAvailability.NotAccessible)]
    [InlineData(false, true, true, MediaAvailability.NotAccessible)]
    [InlineData(false, false, false, MediaAvailability.NotFound)]
    [InlineData(false, false, true, MediaAvailability.NotFound)]
    public void Classify_MapsEveryInputCombination(
        bool resolvedWithSecurity,
        bool? resolvedIgnoringSecurity,
        bool hasContent,
        MediaAvailability expected)
    {
        var actual = MediaAvailabilityClassifier.Classify(resolvedWithSecurity, resolvedIgnoringSecurity, hasContent);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Classify_OnlyReturnsAvailable_WhenResolvedWithSecurityAndHasContent()
    {
        var availableCombinations = 0;

        foreach (var resolvedWithSecurity in new[] { true, false })
        {
            foreach (var resolvedIgnoringSecurity in new bool?[] { null, true, false })
            {
                foreach (var hasContent in new[] { true, false })
                {
                    var actual = MediaAvailabilityClassifier.Classify(resolvedWithSecurity, resolvedIgnoringSecurity, hasContent);

                    if (actual == MediaAvailability.Available)
                    {
                        availableCombinations++;
                        Assert.True(resolvedWithSecurity);
                        Assert.True(hasContent);
                    }
                }
            }
        }

        Assert.Equal(3, availableCombinations);
    }

    [Fact]
    public void DefaultValue_IsUnclassified_NeverAvailable()
    {
        Assert.Equal(MediaAvailability.Unclassified, default(MediaAvailability));
        Assert.NotEqual(MediaAvailability.Available, default(MediaAvailability));
    }
}
