using System.Text.Json.Serialization;
using Axlis.ORM.Core.GraphQL;

namespace Axlis.ORM.GraphQL.Models;

/// <summary>
/// Internal deserialization root for the <c>GetItemChildren</c> GraphQL query.
/// </summary>
internal sealed class GetItemChildrenResponse
{
    /// <summary>Gets the item that holds the children, or <c>null</c> if it was not found.</summary>
    [JsonPropertyName("item")]
    public ItemWithChildren? Item { get; init; }

    /// <summary>The only part of the item that the query asks for.</summary>
    internal sealed class ItemWithChildren
    {
        /// <summary>Gets the page of children.</summary>
        [JsonPropertyName("children")]
        public GraphQLChildrenData? Children { get; init; }
    }
}
