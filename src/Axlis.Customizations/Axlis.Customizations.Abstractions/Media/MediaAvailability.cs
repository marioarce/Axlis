namespace Axlis.Customizations.Abstractions.Media;

/// <summary>
/// Describes whether a requested media item can be served and, when it cannot, the best-known reason.
/// This type is Sitecore-free: adapter packages compute the inputs and hand them to
/// <see cref="MediaAvailabilityClassifier"/>.
/// </summary>
/// <remarks>
/// <see cref="Unclassified"/> is deliberately the zero value, so an uninitialized
/// <see cref="MediaAvailability"/> can never be mistaken for <see cref="Available"/>.
/// </remarks>
public enum MediaAvailability
{
    /// <summary>
    /// The media cannot be served and the reason was not determined (the extra lookup needed to tell
    /// "not found" from "not accessible" was skipped), or no determination has been made yet.
    /// </summary>
    Unclassified = 0,

    /// <summary>
    /// The media resolves with security enforced and has content. It can be served normally.
    /// This is the only servable state.
    /// </summary>
    Available = 1,

    /// <summary>
    /// The media does not resolve with security enforced and does not resolve with security ignored either.
    /// </summary>
    NotFound = 2,

    /// <summary>
    /// The media resolves when security is ignored but not when security is enforced.
    /// The cause is not determined: it can be an access restriction, a language or version mismatch,
    /// a workflow or publishing state, or anything else that makes the enforced lookup fail.
    /// </summary>
    NotAccessible = 3,

    /// <summary>
    /// The media resolves with security enforced but has no content (for example, a media item without a blob).
    /// </summary>
    NoContent = 4,
}
