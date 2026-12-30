using System.Globalization;
using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Date or Datetime field.
/// </summary>
public class DateField : BaseField, IDateField
{
    // The format that Sitecore stores, with a shorter one for dates, and ISO 8601.
    private static readonly string[] Formats =
    [
        "yyyyMMdd'T'HHmmss",
        "yyyyMMdd'T'HHmm",
        "yyyyMMdd",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd",
    ];

    private const int CompactLength = 15;

    /// <param name="innerField">The raw field data.</param>
    public DateField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the raw text. A date that ends in <c>Z</c> is in UTC. Any other date has the kind
    /// <see cref="DateTimeKind.Unspecified"/>, because the text does not tell its time zone.
    /// </remarks>
    public DateTime? Value
    {
        get
        {
            var text = RawValue?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            var isUtc = text!.EndsWith("Z", StringComparison.Ordinal);
            if (isUtc)
            {
                text = text.Substring(0, text.Length - 1);
            }

            // Sitecore can add the ticks to its own format: 20261230T120000:638712345678901234.
            if (text.Length > CompactLength && text[CompactLength] == ':')
            {
                text = text.Substring(0, CompactLength);
            }

            return DateTime.TryParseExact(text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? DateTime.SpecifyKind(parsed, isUtc ? DateTimeKind.Utc : DateTimeKind.Unspecified)
                : null;
        }
    }

    /// <summary>Gets a value indicating whether the field has no usable date.</summary>
    public override bool IsEmpty => Value is null;

    /// <summary>Gets the date, or <see cref="DateTime.MinValue"/> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator DateTime(DateField? field) => field?.Value ?? default;

    /// <summary>Gets the date, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator DateTime?(DateField? field) => field?.Value;
}
