namespace Axlis.Migration.Snapshot;

/// <summary>What one property returned. It has exactly one of the five forms.</summary>
public sealed class Node
{
    private Node()
    {
    }

    public string? Text { get; private set; }

    public SortedDictionary<string, Node>? Properties { get; private set; }

    public List<Node>? Elements { get; private set; }

    public string? Error { get; private set; }

    public bool IsCut { get; private set; }

    public static Node Value(string? text) => new() { Text = text };

    public static Node Object(SortedDictionary<string, Node> properties) => new() { Properties = properties };

    public static Node List(List<Node> elements) => new() { Elements = elements };

    public static Node Failed(string error) => new() { Error = error };

    public static Node Cut() => new() { IsCut = true };
}

/// <summary>The content of a snapshot file.</summary>
public sealed class SnapshotFile
{
    public string Sitecore { get; set; } = string.Empty;

    public string GlassMapper { get; set; } = string.Empty;

    public string Database { get; set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    public string Site { get; set; } = string.Empty;

    public List<SnapshotModel> Models { get; } = new();
}

public sealed class SnapshotModel
{
    public SnapshotModel(string model, Guid templateId)
    {
        Model = model;
        TemplateId = templateId;
    }

    public string Model { get; }

    public Guid TemplateId { get; }

    public List<SnapshotItem> Items { get; } = new();
}

public sealed class SnapshotItem
{
    public SnapshotItem(Guid id, string? path, SortedDictionary<string, Node>? properties)
    {
        Id = id;
        Path = path;
        Properties = properties;
    }

    public Guid Id { get; }

    public string? Path { get; }

    /// <summary><c>null</c> when Glass Mapper does not return the item.</summary>
    public SortedDictionary<string, Node>? Properties { get; }
}
