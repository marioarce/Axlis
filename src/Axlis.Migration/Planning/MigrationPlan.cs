using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;

namespace Axlis.Migration.Planning;

/// <summary>The models that are still to be converted, in the order that needs the least bridging. Lists have a fixed order.</summary>
public sealed class MigrationPlan
{
    /// <summary>The batches. The first one is what to do next.</summary>
    public required IReadOnlyList<PlanBatch> Batches { get; init; }

    /// <summary>Skipped models that a planned model needs. These references need the old library until the end.</summary>
    public required IReadOnlyList<SkippedDependency> SkippedDependencies { get; init; }

    /// <summary>How the mapping file differs from the code.</summary>
    public required MappingDifference Difference { get; init; }
}

/// <summary>Models to convert together.</summary>
public sealed class PlanBatch
{
    /// <summary>The number, starting at 1.</summary>
    public required int Number { get; init; }

    /// <summary>Whether every model of the batch has its template.</summary>
    public bool IsReady => Models.All(model => model.State is MappingState.Matched or MappingState.Confirmed);

    /// <summary>The models.</summary>
    public required IReadOnlyList<PlannedModel> Models { get; init; }

    /// <summary>
    /// Properties of models outside this batch that have one of its classes as their type, and not an interface. The
    /// old library would try to create the converted class itself.
    /// </summary>
    public required IReadOnlyList<DirectReference> NamedDirectly { get; init; }

    /// <summary>
    /// Interfaces that models of this batch have themselves and also use as a property type. Such a property can hold
    /// any model, so it needs the old library until the last class with the interface is converted.
    /// </summary>
    public required IReadOnlyList<OpenReference> OpenReferences { get; init; }
}

/// <summary>A model in a batch.</summary>
public sealed class PlannedModel
{
    /// <summary>The name of the model with its namespace.</summary>
    public required string Model { get; init; }

    /// <summary>Where the model is declared.</summary>
    public required CodeLocation Location { get; init; }

    /// <summary>Whether its template is settled.</summary>
    public required MappingState State { get; init; }

    /// <summary>The template ID, if it is settled.</summary>
    public Guid? TemplateId { get; init; }

    /// <summary>The path of the template, if it is settled.</summary>
    public string? Template { get; init; }

    /// <summary>The members with code that someone wrote. A person has to review them.</summary>
    public required IReadOnlyList<string> OwnLogic { get; init; }
}

/// <summary>A property that names a class directly.</summary>
/// <param name="Model">The model with the property.</param>
/// <param name="Property">The name of the property.</param>
/// <param name="Type">The class that it names.</param>
public sealed record DirectReference(string Model, string Property, string Type);

/// <summary>An interface that properties of a batch have as their type.</summary>
/// <param name="Type">The interface.</param>
/// <param name="Properties">The number of properties.</param>
public sealed record OpenReference(string Type, int Properties);

/// <summary>A skipped model that other models need.</summary>
/// <param name="Model">The skipped model.</param>
/// <param name="NeededBy">The planned models that need it.</param>
public sealed record SkippedDependency(string Model, IReadOnlyList<string> NeededBy);

/// <summary>How a mapping file differs from the code.</summary>
/// <param name="NotInFile">Models that the file does not have. A new run of the mapping adds them.</param>
/// <param name="Outdated">Entries that no longer stand for a model to convert. A new run of the mapping removes them.</param>
/// <param name="GoneDecisions">Confirmed or skipped models that are no longer in the code. A person has to change these entries.</param>
public sealed record MappingDifference(
    IReadOnlyList<string> NotInFile, IReadOnlyList<string> Outdated, IReadOnlyList<string> GoneDecisions);
