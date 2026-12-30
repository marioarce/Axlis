using System.Globalization;
using System.Text;
using Axlis.ORM.Services;

namespace Axlis.ORM.Caching;

/// <summary>
/// Identifies a cached item. This is the only place where item cache keys are built, so everything
/// that makes two results different (language, site, shape, ...) must be a part of this type.
/// </summary>
internal readonly record struct ItemCacheKey
{
    /// <summary>The source name for items that come from the GraphQL API.</summary>
    public const string GraphQLSource = "graphql";

    private const string Prefix = "axlis:item";
    private const string BaseTemplatesPrefix = "axlis:base-templates";
    private const string IdKind = "id";
    private const string PathKind = "path";

    // Always in lower case, so that the keys of the same item are equal and have the same text.
    private readonly string _source = GraphQLSource;
    private readonly string _database = string.Empty;
    private readonly string _site = string.Empty;
    private readonly string _language = string.Empty;
    private readonly string _identityKind;
    private readonly string _identity;

    private ItemCacheKey(string identityKind, string identity, string language, ItemShape shape)
    {
        _identityKind = identityKind;
        _identity = identity;
        Language = language;
        Shape = shape;
    }

    /// <summary>Gets where the item comes from.</summary>
    public string Source
    {
        get => _source;
        init => _source = value.ToLowerInvariant();
    }

    /// <summary>Gets the database name. Empty for sources that serve a single database.</summary>
    public string Database
    {
        get => _database;
        init => _database = value.ToLowerInvariant();
    }

    /// <summary>Gets the site name. Empty when the item is not fetched for a specific site.</summary>
    public string Site
    {
        get => _site;
        init => _site = value.ToLowerInvariant();
    }

    /// <summary>Gets the item language.</summary>
    public string Language
    {
        get => _language;
        init => _language = value.ToLowerInvariant();
    }

    /// <summary>Gets the item version, or <c>null</c> for the latest one.</summary>
    public int? Version { get; init; }

    /// <summary>Gets how much of the item is stored.</summary>
    public ItemShape Shape { get; init; }

    /// <summary>Creates a key for an item ID (any GUID format) or a Sitecore path.</summary>
    /// <param name="idOrPath">The item ID or path.</param>
    /// <param name="language">The item language.</param>
    /// <param name="shape">How much of the item is stored.</param>
    public static ItemCacheKey Create(string idOrPath, string language, ItemShape shape)
    {
        ArgumentNullException.ThrowIfNull(idOrPath);

        var (kind, identity) = Normalize(idOrPath);
        return new ItemCacheKey(kind, identity, language, shape);
    }

    /// <summary>Creates the key for a request.</summary>
    /// <param name="sourceName">The name of the item source.</param>
    /// <param name="request">The request, resolved by the source.</param>
    /// <param name="defaultLanguage">The language of the items when the source does not know it.</param>
    public static ItemCacheKey Create(string sourceName, ItemRequest request, string defaultLanguage)
        => Create(request.IdOrPath, request.Language ?? defaultLanguage, request.Shape) with
        {
            Source = sourceName,
            Database = request.Database ?? string.Empty,
            Site = request.Site ?? string.Empty,
            Version = request.Version
        };

    /// <summary>
    /// Creates the text key for the base templates of a template. They are the same in every language and version.
    /// </summary>
    /// <param name="sourceName">The name of the item source.</param>
    /// <param name="request">The request for an item of the template, resolved by the source.</param>
    /// <param name="templateId">The ID of the template, normalized.</param>
    public static string ForBaseTemplates(string sourceName, ItemRequest request, string templateId)
    {
        var builder = new StringBuilder(BaseTemplatesPrefix);
        Append(builder, sourceName.ToLowerInvariant());
        Append(builder, (request.Database ?? string.Empty).ToLowerInvariant());
        Append(builder, (request.Site ?? string.Empty).ToLowerInvariant());
        Append(builder, templateId);
        return builder.ToString();
    }

    /// <summary>Returns the key of another ID or path of the same item. All other parts are kept.</summary>
    /// <param name="idOrPath">The other ID or path.</param>
    public ItemCacheKey ForAlias(string idOrPath)
    {
        var alias = Create(idOrPath, Language, Shape);
        return alias with
        {
            Source = Source,
            Database = Database,
            Site = Site,
            Version = Version
        };
    }

    /// <summary>
    /// Returns the text key for the cache provider. Every part is preceded by its length, so the content
    /// of one part can never be read as another part.
    /// </summary>
    public override string ToString()
    {
        var builder = new StringBuilder(Prefix);
        Append(builder, Source);
        Append(builder, Database);
        Append(builder, Site);
        Append(builder, Language);
        Append(builder, Version?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
        Append(builder, Shape == ItemShape.Full ? "full" : "flat");
        Append(builder, _identityKind);
        Append(builder, _identity);
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, string part)
        => builder.Append('|').Append(part.Length).Append(':').Append(part);

    private static (string Kind, string Identity) Normalize(string idOrPath)
    {
        if (Guid.TryParse(idOrPath, out var id))
        {
            return (IdKind, id.ToString("N"));
        }

        var path = idOrPath.Trim().TrimEnd('/');
        return (PathKind, path.ToLowerInvariant());
    }
}
