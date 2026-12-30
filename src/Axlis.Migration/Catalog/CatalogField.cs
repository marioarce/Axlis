using System.Text.Json.Serialization;

namespace Axlis.Migration.Catalog;

/// <summary>A field that a Sitecore template defines itself.</summary>
public sealed class CatalogField
{
    /// <summary>The ID of the field item.</summary>
    [JsonPropertyOrder(0)]
    public required Guid Id { get; init; }

    /// <summary>The name of the field.</summary>
    [JsonPropertyOrder(1)]
    public required string Name { get; init; }

    /// <summary>
    /// The Sitecore field type, for example <c>Single-Line Text</c>. It is empty when Sitecore stores no type for
    /// the field. Code that needs the type must then report the field as unclear, not guess a type.
    /// </summary>
    [JsonPropertyOrder(2)]
    public required string Type { get; init; }

    /// <summary>The name of the section that holds the field.</summary>
    [JsonPropertyOrder(3)]
    public required string Section { get; init; }

    /// <summary>Whether the field has one value for all languages and versions.</summary>
    [JsonPropertyOrder(4)]
    public required bool Shared { get; init; }

    /// <summary>Whether the field has one value for all versions of a language.</summary>
    [JsonPropertyOrder(5)]
    public required bool Unversioned { get; init; }
}
