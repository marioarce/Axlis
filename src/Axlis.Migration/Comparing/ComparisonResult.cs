namespace Axlis.Migration.Comparing;

/// <summary>A setting with which the two snapshots were made, and in which they differ.</summary>
/// <param name="Name">The name of the setting, such as <c>database</c>.</param>
/// <param name="Before">Its value in the first file.</param>
/// <param name="After">Its value in the second file.</param>
public sealed record SettingDifference(string Name, string Before, string After);

/// <summary>A value that is not the same in both snapshots, or that could not be read in both.</summary>
/// <param name="Model">The model.</param>
/// <param name="Property">The property, without the numbers of list elements, such as <c>Slides[].Heading</c>.</param>
/// <param name="ItemId">The ID of the item.</param>
/// <param name="ItemPath">The path of the item.</param>
/// <param name="At">The property with the numbers of list elements.</param>
/// <param name="Before">What the first file has: a text in quotes, <c>null</c>, or a few words.</param>
/// <param name="After">What the second file has.</param>
public sealed record ValueDifference(
    string Model, string Property, string ItemId, string ItemPath, string At, string Before, string After);

/// <summary>A model or an item that only one of the files has.</summary>
/// <param name="Model">The model.</param>
/// <param name="ItemPath">The path of the item, or <c>null</c> when the whole model is in one file only.</param>
public sealed record UnmatchedEntry(string Model, string? ItemPath);

/// <summary>What <see cref="SnapshotComparer"/> found.</summary>
public sealed class ComparisonResult
{
    /// <summary>The settings that differ. With any, nothing else was compared.</summary>
    public required IReadOnlyList<SettingDifference> Settings { get; init; }

    /// <summary>The values that differ.</summary>
    public required IReadOnlyList<ValueDifference> Differences { get; init; }

    /// <summary>Models and items that only the first file has.</summary>
    public required IReadOnlyList<UnmatchedEntry> OnlyBefore { get; init; }

    /// <summary>Models and items that only the second file has.</summary>
    public required IReadOnlyList<UnmatchedEntry> OnlyAfter { get; init; }

    /// <summary>Errors that are the same in both files. The value is not tested.</summary>
    public required IReadOnlyList<ValueDifference> SameErrors { get; init; }

    /// <summary>Items that Glass Mapper did not return, both times. They are not tested.</summary>
    public required IReadOnlyList<UnmatchedEntry> NotReturned { get; init; }

    /// <summary>The models that both files have.</summary>
    public required int Models { get; init; }

    /// <summary>The models without any difference.</summary>
    public required int EqualModels { get; init; }

    /// <summary>The items that both files have.</summary>
    public required int Items { get; init; }

    /// <summary>The items without any difference.</summary>
    public required int EqualItems { get; init; }

    /// <summary>The values that are the same in both files.</summary>
    public required int EqualValues { get; init; }

    /// <summary>The places where the page stopped in both files.</summary>
    public required int Cut { get; init; }

    /// <summary>The properties that only the second file has. They are no difference.</summary>
    public required int NewProperties { get; init; }

    /// <summary>Whether the two snapshots differ.</summary>
    public bool HasDifferences => Settings.Count + Differences.Count + OnlyBefore.Count + OnlyAfter.Count > 0;
}
