namespace Axlis.Customizations.Abstractions.Media;

/// <summary>
/// Pure, Sitecore-free decision logic that maps the outcome of media lookups to a
/// <see cref="MediaAvailability"/>. Adapter packages perform the lookups and pass in the results,
/// which keeps this logic unit-testable without a Sitecore instance.
/// </summary>
public static class MediaAvailabilityClassifier
{
    /// <summary>
    /// Classifies a media request from the results of its lookups.
    /// </summary>
    /// <param name="resolvedWithSecurity">
    /// <see langword="true"/> when the media resolved with security enforced.
    /// </param>
    /// <param name="resolvedIgnoringSecurity">
    /// <see langword="true"/> when the media resolved with security ignored; <see langword="false"/> when it did not;
    /// <see langword="null"/> when that lookup was not performed. Only consulted when
    /// <paramref name="resolvedWithSecurity"/> is <see langword="false"/>.
    /// </param>
    /// <param name="hasContent">
    /// <see langword="true"/> when the resolved media has content. Only consulted when
    /// <paramref name="resolvedWithSecurity"/> is <see langword="true"/>.
    /// </param>
    /// <returns>
    /// <see cref="MediaAvailability.Available"/> when the media resolves with security enforced and has content;
    /// <see cref="MediaAvailability.NoContent"/> when it resolves but has no content;
    /// <see cref="MediaAvailability.Unclassified"/> when it does not resolve and the ignoring-security lookup was skipped;
    /// otherwise <see cref="MediaAvailability.NotAccessible"/> or <see cref="MediaAvailability.NotFound"/>.
    /// </returns>
    public static MediaAvailability Classify(bool resolvedWithSecurity, bool? resolvedIgnoringSecurity, bool hasContent)
    {
        if (resolvedWithSecurity)
        {
            return hasContent ? MediaAvailability.Available : MediaAvailability.NoContent;
        }

        if (resolvedIgnoringSecurity is null)
        {
            return MediaAvailability.Unclassified;
        }

        return resolvedIgnoringSecurity.Value ? MediaAvailability.NotAccessible : MediaAvailability.NotFound;
    }
}
