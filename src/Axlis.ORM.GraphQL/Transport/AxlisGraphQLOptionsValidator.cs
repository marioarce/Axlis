using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL.Transport;

/// <summary>Finds mistakes in the options for sites, which would otherwise send requests to the wrong endpoint.</summary>
public sealed class AxlisGraphQLOptionsValidator : IValidateOptions<AxlisGraphQLOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, AxlisGraphQLOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = FindDuplicates(options.SiteEndpoints, nameof(options.SiteEndpoints))
            .Concat(FindDuplicates(options.SiteApiKeys, nameof(options.SiteApiKeys)))
            .Concat((options.SiteEndpoints ?? [])
                .Where(site => !IsWebAddress(site.Value))
                .Select(site => $"The endpoint of the site '{site.Key}' in {nameof(options.SiteEndpoints)} is not a full web address."))
            .Concat((options.SiteApiKeys ?? []).Keys
                .Where(site => options.FindSiteName(site) == null)
                .Select(site => $"The site '{site}' in {nameof(options.SiteApiKeys)} is not in {nameof(options.SiteEndpoints)}."))
            .Concat((options.SiteApiKeys ?? [])
                .Where(site => string.IsNullOrWhiteSpace(site.Value))
                .Select(site => $"The API key of the site '{site.Key}' in {nameof(options.SiteApiKeys)} is empty. Leave the site out to use {nameof(options.ApiKey)}."))
            .ToList();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsWebAddress(string? address)
        => Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static IEnumerable<string> FindDuplicates(Dictionary<string, string>? values, string option)
        => (values ?? [])
            .GroupBy(entry => entry.Key, entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .Where(names => names.Count() > 1)
            .Select(names => $"{option} has the same site more than once: {string.Join(", ", names)}. Letter case makes no difference.");
}
