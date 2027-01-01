namespace Axlis.Migration.Planning;

/// <summary>How far a migration is.</summary>
public sealed class MigrationStatus
{
    /// <summary>
    /// Axlis classes with a template. New classes that were never old models count too, because the code does not
    /// show the difference.
    /// </summary>
    public required int Converted { get; init; }

    /// <summary>Models with a settled template.</summary>
    public required int Ready { get; init; }

    /// <summary>Models that need a decision about their template.</summary>
    public required int NeedsPerson { get; init; }

    /// <summary>Models that are not converted, because a person said so.</summary>
    public required int Skipped { get; init; }

    /// <summary>Calls to the old libraries.</summary>
    public required int OldLibraryCalls { get; init; }

    /// <summary>Calls of <c>GlassBridge.Read</c>. Glass Mapper makes those values.</summary>
    public required int BridgeReads { get; init; }

    /// <summary>Models and model interfaces that still belong to an old library.</summary>
    public required int OldModels { get; init; }

    /// <summary>How the mapping file differs from the code.</summary>
    public required MappingDifference Difference { get; init; }

    /// <summary>All models that are converted or still to be converted. Skipped models are not part of it.</summary>
    public int Total => Converted + Ready + NeedsPerson + Difference.NotInFile.Count;

    /// <summary>The converted part of <see cref="Total"/>, rounded down. It is <c>null</c> without any model.</summary>
    public int? Percentage => Total == 0 ? null : Converted * 100 / Total;

    /// <summary>Whether the scanned code no longer uses the old libraries.</summary>
    public bool CanRemoveOldLibrary => OldLibraryCalls == 0 && OldModels == 0 && BridgeReads == 0;
}
