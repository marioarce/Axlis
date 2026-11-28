namespace Axlis.Customizations.Abstractions.Media;

/// <summary>
/// The in-place response written for a media request that cannot be served: a plain-text 404 with no redirect.
/// Kept here, rather than inside an adapter package, so the response contract is defined once and covered by tests.
/// </summary>
public static class MissingMediaResponseDefaults
{
    /// <summary>
    /// The HTTP status code of the response.
    /// </summary>
    public const int StatusCode = 404;

    /// <summary>
    /// The <c>Content-Type</c> of the response.
    /// </summary>
    public const string ContentType = "text/plain";

    /// <summary>
    /// The body of the response.
    /// </summary>
    public const string Body = "Not Found";
}
