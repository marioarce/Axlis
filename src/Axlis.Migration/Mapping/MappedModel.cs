namespace Axlis.Migration.Mapping;

/// <summary>How far it is settled which template a model stands for.</summary>
public enum MappingState
{
    /// <summary>The code and the catalog give one answer.</summary>
    Matched,

    /// <summary>There is a hint, but a person has to choose the template.</summary>
    Suggested,

    /// <summary>There is no candidate.</summary>
    Unmatched,

    /// <summary>A person chose the template.</summary>
    Confirmed,

    /// <summary>A person decided that this model is not converted.</summary>
    Skipped,
}

/// <summary>A model and the template that it stands for.</summary>
public sealed class MappedModel
{
    /// <summary>The name of the model with its namespace.</summary>
    public required string Model { get; init; }

    /// <summary>The template ID. Only <see cref="MappingState.Matched"/> and <see cref="MappingState.Confirmed"/> have it.</summary>
    public Guid? TemplateId { get; init; }

    /// <summary>The path of the template, for people. The ID is what counts.</summary>
    public string? Template { get; init; }

    /// <summary>The state.</summary>
    public required MappingState State { get; init; }

    /// <summary>Why the model has this state. A person's decision has no reason.</summary>
    public string? Reason { get; init; }

    /// <summary>The templates to choose from, the best one first.</summary>
    public IReadOnlyList<TemplateCandidate> Candidates { get; init; } = [];

    /// <summary>Whether a person set the state. A new run keeps these entries.</summary>
    public bool IsDecided => State is MappingState.Confirmed or MappingState.Skipped;
}

/// <summary>A template that a model may stand for.</summary>
/// <param name="TemplateId">The template ID.</param>
/// <param name="Template">The path of the template.</param>
/// <param name="Fields">How many properties of the model are fields of the template or its base templates.</param>
/// <param name="Properties">How many properties of the model read a field.</param>
public sealed record TemplateCandidate(Guid TemplateId, string Template, int Fields, int Properties);
