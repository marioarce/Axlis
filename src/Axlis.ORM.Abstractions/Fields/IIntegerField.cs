namespace Axlis.ORM.Fields;

/// <summary>
/// Represents a Sitecore Integer field.
/// </summary>
public interface IIntegerField : IBaseField
{
    /// <summary>Gets the number, or <c>null</c> when the field has no text or its text is not a whole number.</summary>
    int? Value { get; }
}
