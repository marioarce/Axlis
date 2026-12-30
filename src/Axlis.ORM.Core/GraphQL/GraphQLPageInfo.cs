using System.Text.Json.Serialization;

namespace Axlis.ORM.Core.GraphQL;

/// <summary>
/// Position of a page of results, as returned by the Sitecore Headless GraphQL API.
/// </summary>
public sealed class GraphQLPageInfo
{
    /// <summary>Gets or sets a value indicating whether more results follow this page.</summary>
    [JsonPropertyName("hasNext")]
    public bool HasNext { get; set; }

    /// <summary>Gets or sets the cursor to ask for the next page with.</summary>
    [JsonPropertyName("endCursor")]
    public string? EndCursor { get; set; }
}
