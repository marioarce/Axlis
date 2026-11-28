using Axlis.Customizations.Abstractions.Media;
using Microsoft.Extensions.Logging;
using Sitecore.DependencyInjection;
using Sitecore.Resources.Media;
using Sitecore.SecurityModel;
using System.Web;

namespace Axlis.Customizations.Handlers;

/* DevNote
 * Configuration (manual — nothing is registered automatically, see README):
 *   Namespace : Axlis.Customizations.Handlers
 *   Assembly  : Axlis.Customizations.Handlers.Sitecore102
 *   Class     : Axlis.Customizations.Handlers.MissingMediaRequestHandler
 *   Web.config: change the `type` of the existing entry that registers Sitecore.Resources.Media.MediaRequestHandler.
 *
 * Design: a pre-check, deliberately WITHOUT a try/catch and WITHOUT Thread.ResetAbort. Every request this handler
 * decides it cannot serve is answered in place (plain 404, CompleteRequest) so no code path here ever relies on
 * Response.Redirect / Response.End, both of which end a request by throwing ThreadAbortException. Only a request
 * that resolves to media with content is delegated to the stock implementation, unchanged.
 *
 * The pure decision logic lives in Axlis.Customizations.Abstractions (MediaAvailabilityClassifier) so it is unit
 * tested; this class only performs the Sitecore lookups and writes the response.
 */

/// <summary>
/// A replacement for the stock Sitecore media request handler that answers media requests it cannot serve with an
/// in-place plain-text 404 instead of a redirect, so a missing-media request never ends in a
/// <see cref="System.Threading.ThreadAbortException"/>.
/// </summary>
/// <remarks>
/// A request is answered with a 404 when the media cannot be resolved with security enforced, or resolves but has no
/// content. A request that resolves to media with content is passed to the stock handler unchanged, so caching,
/// resizing and streaming behave exactly as before. Because the 404 is written without a redirect, media the
/// requesting user is not allowed to read also returns 404 rather than a login redirect; see the package README.
/// </remarks>
public sealed class MissingMediaRequestHandler : MediaRequestHandler
{
    private const string Tag = "[MissingMediaRequestHandler]";

    /// <summary>
    /// Serves the media request, or writes an in-place 404 when the media cannot be served.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <returns>
    /// <see langword="false"/> when the request cannot be parsed as a media request (the stock handler's own contract
    /// for that case); otherwise <see langword="true"/> once the request has been served or answered with a 404.
    /// </returns>
    protected override bool DoProcessRequest(HttpContext context)
    {
        var request = GetMediaRequest(context.Request);
        var mediaUri = request?.MediaUri;

        if (mediaUri is null)
        {
            return false;
        }

        var media = MediaManager.GetMedia(mediaUri);
        var hasContent = media?.MediaData?.HasContent == true;
        var availability = MediaAvailabilityClassifier.Classify(media is not null, null, hasContent);

        if (availability == MediaAvailability.Available)
        {
            return base.DoProcessRequest(context);
        }

        var logger = ResolveLogger();

        // The extra, security-ignoring lookup only exists to put a precise reason in a debug log line, so it is
        // skipped entirely unless debug logging is on. It never changes the response.
        if (availability == MediaAvailability.Unclassified && logger?.IsEnabled(LogLevel.Debug) == true)
        {
            availability = MediaAvailabilityClassifier.Classify(false, ExistsIgnoringSecurity(mediaUri), false);
        }

        logger?.LogDebug("{Tag} Media request answered with 404. Path: {MediaPath}. Reason: {Availability}.", Tag, mediaUri.MediaPath, availability);

        WriteNotFound(context);
        context.ApplicationInstance?.CompleteRequest();

        return true;
    }

    /// <summary>
    /// Checks whether the media resolves when security is ignored. Used only to classify a 404 for logging.
    /// </summary>
    /// <param name="mediaUri">The media being requested.</param>
    /// <returns><see langword="true"/> when the media resolves with security ignored.</returns>
    private static bool ExistsIgnoringSecurity(MediaUri mediaUri)
    {
        using (new SecurityDisabler())
        {
            return MediaManager.GetMedia(mediaUri) is not null;
        }
    }

    /// <summary>
    /// Writes the plain-text 404 described by <see cref="MissingMediaResponseDefaults"/> to the response, in place.
    /// Existing response headers set by other modules are left untouched.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    private static void WriteNotFound(HttpContext context)
    {
        var response = context.Response;

        response.Clear();
        response.TrySkipIisCustomErrors = true;
        response.StatusCode = MissingMediaResponseDefaults.StatusCode;
        response.ContentType = MissingMediaResponseDefaults.ContentType;
        response.Cache.SetCacheability(HttpCacheability.NoCache);
        response.Write(MissingMediaResponseDefaults.Body);
    }

    /// <summary>
    /// Resolves the optional logger. Only called on the 404 path, so a served request pays nothing for logging.
    /// </summary>
    /// <returns>The logger, or <see langword="null"/> when none is registered.</returns>
    private static ILogger<MissingMediaRequestHandler>? ResolveLogger()
    {
        return ServiceLocator.ServiceProvider.GetService(typeof(ILogger<MissingMediaRequestHandler>)) as ILogger<MissingMediaRequestHandler>;
    }
}
