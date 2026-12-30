using System.Collections.Specialized;
using System.Net;
using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Name Value List field.
/// </summary>
public class NameValueListField : BaseField, INameValueListField
{
    /// <param name="innerField">The raw field data.</param>
    public NameValueListField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    /// <remarks>
    /// Sitecore stores the list as <c>name=value&amp;name=value</c>, URL-encoded. Every read returns a new
    /// collection, so a change to it does not reach other readers.
    /// </remarks>
    public NameValueCollection Value => Parse(RawValue);

    /// <summary>Gets the names and values, or an empty collection when there are none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator NameValueCollection(NameValueListField? field) => field?.Value ?? [];

    private static NameValueCollection Parse(string? text)
    {
        var result = new NameValueCollection();
        foreach (var pair in (text ?? string.Empty).Split('&'))
        {
            if (pair.Length == 0)
            {
                continue;
            }

            var separator = pair.IndexOf('=');
            var name = separator < 0 ? pair : pair.Substring(0, separator);
            var value = separator < 0 ? string.Empty : pair.Substring(separator + 1);
            result.Add(WebUtility.UrlDecode(name), WebUtility.UrlDecode(value));
        }

        return result;
    }
}
