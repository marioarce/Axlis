namespace Axlis.ORM.Fields;

/// <summary>
/// Represents a Sitecore Date or Datetime field.
/// </summary>
public interface IDateField : IBaseField
{
    /// <summary>Gets the date, or <c>null</c> when the field has no text or its text is not a date.</summary>
    DateTime? Value { get; }
}
