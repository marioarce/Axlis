namespace Axlis.ORM.Contracts;

/// <summary>How a check ended.</summary>
public enum ContractOutcome
{
    /// <summary>The source does what the contract says.</summary>
    Passed,

    /// <summary>The source does something else. The message says what.</summary>
    Failed,

    /// <summary>The check could not run. The message says what it needs.</summary>
    Skipped
}

/// <summary>The result of one check.</summary>
public sealed class ContractResult
{
    internal ContractResult(string check, ContractOutcome outcome, string? message = null)
    {
        Check = check;
        Outcome = outcome;
        Message = message;
    }

    /// <summary>Gets the name of the check.</summary>
    public string Check { get; }

    /// <summary>Gets how the check ended.</summary>
    public ContractOutcome Outcome { get; }

    /// <summary>Gets the reason, or <c>null</c> if the check passed.</summary>
    public string? Message { get; }

    /// <inheritdoc/>
    public override string ToString() => Message == null ? $"{Outcome}: {Check}" : $"{Outcome}: {Check}. {Message}";
}
