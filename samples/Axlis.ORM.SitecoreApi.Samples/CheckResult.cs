namespace Axlis.ORM.SitecoreApi.Samples;

/// <summary>What came out of a check.</summary>
public enum Outcome
{
    /// <summary>The source returns what Sitecore returns.</summary>
    Passed,

    /// <summary>The source returns something else, or threw an exception.</summary>
    Failed,

    /// <summary>The item or the site has nothing to check this with.</summary>
    Skipped,

    /// <summary>A measurement, for information.</summary>
    Info
}

/// <summary>The result of one check.</summary>
public sealed class CheckResult(Outcome outcome, string item, string name, string details)
{
    /// <summary>Gets what came out.</summary>
    public Outcome Outcome { get; } = outcome;

    /// <summary>Gets the path of the item.</summary>
    public string Item { get; } = item;

    /// <summary>Gets the name of the check.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the reason, or the values that differ.</summary>
    public string Details { get; } = details;
}
