using Axlis.Migration.Scanning;

namespace Axlis.Migration.Checking;

/// <summary>How much a finding matters.</summary>
public enum CheckLevel
{
    /// <summary>A property stays empty or gives a wrong value.</summary>
    Error,

    /// <summary>Something that does not work yet, such as a call to the old library.</summary>
    Warning,

    /// <summary>Good to know.</summary>
    Information,
}

/// <summary>One thing that <see cref="ModelChecker"/> found.</summary>
/// <param name="Level">How much it matters.</param>
/// <param name="Model">The name of the class with its namespace.</param>
/// <param name="Location">The place.</param>
/// <param name="Text">What it is.</param>
public sealed record CheckFinding(CheckLevel Level, string Model, CodeLocation Location, string Text);

/// <summary>The result of <see cref="ModelChecker"/>.</summary>
public sealed class CheckResult
{
    /// <summary>The number of Axlis classes that were checked.</summary>
    public required int Classes { get; init; }

    /// <summary>The findings, errors first, then by file and line.</summary>
    public required IReadOnlyList<CheckFinding> Findings { get; init; }

    /// <summary>Whether there is an error.</summary>
    public bool HasErrors => Findings.Any(finding => finding.Level == CheckLevel.Error);
}
