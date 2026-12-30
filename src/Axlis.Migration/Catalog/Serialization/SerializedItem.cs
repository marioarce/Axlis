namespace Axlis.Migration.Catalog.Serialization;

/// <summary>The parts of a serialized item that a template catalog needs.</summary>
internal sealed class SerializedItem
{
    public required string File { get; init; }

    public required Guid Id { get; init; }

    public required Guid ParentId { get; init; }

    public required Guid TemplateId { get; init; }

    public required string Path { get; init; }

    /// <summary>The values that the item itself stores, by field ID.</summary>
    public required IReadOnlyDictionary<Guid, string> SharedFields { get; init; }

    /// <summary>The item name. The formats that have it apart from the path always repeat it there.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    public string? GetValue(Guid fieldId) => SharedFields.GetValueOrDefault(fieldId);
}
