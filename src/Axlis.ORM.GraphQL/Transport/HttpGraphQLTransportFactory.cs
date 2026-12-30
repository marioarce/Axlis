using Axlis.ORM.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.GraphQL.Transport;

/// <summary>
/// Default <see cref="IGraphQLTransportFactory"/> that creates <see cref="HttpGraphQLTransport"/>
/// instances backed by named <see cref="HttpClient"/>s registered via <see cref="IHttpClientFactory"/>.
/// <para>
/// Single-site deployments use the named client <c>"Axlis.GraphQL"</c>.<br/>
/// A site in <see cref="AxlisGraphQLOptions.SiteEndpoints"/> uses the same client with its own endpoint and API key.<br/>
/// Any other site key uses the named client <c>"Axlis.GraphQL.{siteKey}"</c>, which the application must register.
/// </para>
/// </summary>
public sealed class HttpGraphQLTransportFactory : IGraphQLTransportFactory
{
    /// <summary>The named <see cref="HttpClient"/> used for the default single-site endpoint.</summary>
    public const string DefaultClientName = "Axlis.GraphQL";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AxlisGraphQLOptions? _options;
    private readonly ILoggerFactory? _loggerFactory;

    /// <summary>
    /// Initializes a new instance of <see cref="HttpGraphQLTransportFactory"/>.
    /// </summary>
    /// <param name="httpClientFactory">Factory for creating named <see cref="HttpClient"/>s.</param>
    /// <param name="loggerFactory">Optional logger factory; passed through to each transport instance.</param>
    public HttpGraphQLTransportFactory(
        IHttpClientFactory httpClientFactory,
        ILoggerFactory? loggerFactory = null)
    {
        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="HttpGraphQLTransportFactory"/> that knows the endpoints of the sites.
    /// </summary>
    /// <param name="httpClientFactory">Factory for creating named <see cref="HttpClient"/>s.</param>
    /// <param name="options">GraphQL transport options, with the endpoints and API keys of the sites.</param>
    /// <param name="loggerFactory">Logger factory passed through to each transport instance, or <c>null</c>.</param>
    public HttpGraphQLTransportFactory(
        IHttpClientFactory httpClientFactory,
        IOptions<AxlisGraphQLOptions> options,
        ILoggerFactory? loggerFactory)
        : this(httpClientFactory, loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
    }

    /// <inheritdoc/>
    public IGraphQLTransport Create(string? siteKey = null)
    {
        var endpoint = string.IsNullOrEmpty(siteKey) ? null : _options?.SiteEndpoints.FindValue(siteKey);
        var clientName = string.IsNullOrEmpty(siteKey) || endpoint != null
            ? DefaultClientName
            : $"{DefaultClientName}.{siteKey}";

        var httpClient = _httpClientFactory.CreateClient(clientName);
        if (endpoint != null)
        {
            httpClient.BaseAddress = new Uri(endpoint);
            if (_options!.SiteApiKeys.FindValue(siteKey!) is { Length: > 0 } apiKey)
            {
                httpClient.DefaultRequestHeaders.Remove(AxlisGraphQLOptions.ApiKeyHeaderName);
                httpClient.DefaultRequestHeaders.TryAddWithoutValidation(AxlisGraphQLOptions.ApiKeyHeaderName, apiKey);
            }
        }

        var logger = _loggerFactory?.CreateLogger<HttpGraphQLTransport>();
        return new HttpGraphQLTransport(httpClient, logger);
    }
}
