namespace Axlis.ORM.GraphQL.Transport;

/// <summary>
/// Configuration options for the Axlis GraphQL HTTP transport.
/// Bind to the <c>"AxlisGraphQL"</c> configuration section via <c>AddAxlisORMGraphQL()</c>.
/// </summary>
public sealed class AxlisGraphQLOptions
{
    private string _language = DefaultLanguage;

    /// <summary>The default configuration section name.</summary>
    public const string SectionName = "AxlisGraphQL";

    /// <summary>Default maximum items per batch query.</summary>
    public const int DefaultBatchSize = 10;

    /// <summary>Default HTTP request timeout in seconds.</summary>
    public const int DefaultTimeoutSeconds = 60;

    /// <summary>Default pooled connection lifetime in minutes.</summary>
    public const int DefaultPooledConnectionLifetimeMinutes = 5;

    /// <summary>Default item language.</summary>
    public const string DefaultLanguage = "en";

    /// <summary>Sitecore API key header name.</summary>
    public const string ApiKeyHeaderName = "sc_apikey";

    /// <summary>
    /// Gets or sets the Sitecore Headless GraphQL endpoint URL.
    /// Used as the default when no site-specific endpoint is configured.
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional API key sent in the <c>sc_apikey</c> request header.
    /// Prefer injecting this from a secrets manager rather than plain config.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the language of the items to fetch, for example <c>da-DK</c>. An empty value means the default.
    /// Default: <see cref="DefaultLanguage"/>.
    /// </summary>
    public string Language
    {
        get => _language;
        set => _language = string.IsNullOrWhiteSpace(value) ? DefaultLanguage : value.Trim();
    }

    /// <summary>
    /// Gets or sets the maximum number of items included in a single batch GraphQL query.
    /// Default: <see cref="DefaultBatchSize"/>. Values above 50 are used as 50.
    /// Larger batches load fewer children with each item, to stay under the Experience Edge limit of
    /// 1,000 entities per request. The other children are loaded when they are used.
    /// </summary>
    public int BatchSize { get; set; } = DefaultBatchSize;

    /// <summary>
    /// Gets or sets the HTTP request timeout in seconds. Default: <see cref="DefaultTimeoutSeconds"/>.
    /// </summary>
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;

    /// <summary>
    /// Gets or sets how long (minutes) a pooled HTTP connection may be reused before being replaced.
    /// Default: <see cref="DefaultPooledConnectionLifetimeMinutes"/>.
    /// </summary>
    public int PooledConnectionLifetimeMinutes { get; set; } = DefaultPooledConnectionLifetimeMinutes;

    /// <summary>
    /// Gets or sets per-site endpoint overrides for multi-site deployments.
    /// Key: site key string (matches <c>ISiteContext.SiteKey</c>, in any letter case); Value: full endpoint URL.
    /// When <c>null</c> or when a site key is not found, <see cref="Endpoint"/> is used.
    /// </summary>
    public Dictionary<string, string>? SiteEndpoints { get; set; }

    /// <summary>
    /// Gets or sets the API keys of sites in <see cref="SiteEndpoints"/> that have their own.
    /// A site without one uses <see cref="ApiKey"/>.
    /// </summary>
    public Dictionary<string, string>? SiteApiKeys { get; set; }
}
