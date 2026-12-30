namespace Axlis.ORM.Fields;

/// <summary>
/// Represents a Sitecore Number field.
/// </summary>
public interface INumberField : IBaseField
{
    /// <summary>Gets the number, or <c>null</c> when the field has no text or its text is not a number.</summary>
    decimal? Value { get; }
}
