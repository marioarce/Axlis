using System.Collections.Specialized;

namespace Axlis.ORM.Fields;

/// <summary>
/// Represents a Sitecore Name Value List field.
/// </summary>
public interface INameValueListField : IBaseField
{
    /// <summary>Gets the names and values. The collection is empty when the field has no text.</summary>
    NameValueCollection Value { get; }
}
