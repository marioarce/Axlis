using System.Text.Json.Serialization;

namespace Axlis.Migration.Catalog;

/// <summary>A Sitecore template, with the fields it defines itself.</summary>
public sealed class CatalogTemplate
{
    /// <summary>The ID of the template item.</summary>
    [JsonPropertyOrder(0)]
    public required Guid Id { get; init; }

    /// <summary>The name of the template.</summary>
    [JsonPropertyOrder(1)]
    public required string Name { get; init; }

    /// <summary>The full path of the template item.</summary>
    [JsonPropertyOrder(2)]
    public required string Path { get; init; }

    /// <summary>The IDs of the direct base templates, in the order they have in Sitecore.</summary>
    [JsonPropertyOrder(3)]
    public required IReadOnlyList<Guid> BaseTemplateIds { get; init; }

    /// <summary>The fields the template defines itself. <see cref="TemplateCatalog.GetAllFields"/> adds the inherited ones.</summary>
    [JsonPropertyOrder(4)]
    public required IReadOnlyList<CatalogField> Fields { get; init; }
}
