using System.Globalization;
using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Number field.
/// </summary>
public class NumberField : BaseField, INumberField
{
    /// <param name="innerField">The raw field data.</param>
    public NumberField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the raw text, with a point as the decimal separator. Uses <see cref="ItemTemplateField.NumberValue"/>
    /// only when there is no text.
    /// </remarks>
    public decimal? Value
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(RawValue))
            {
                return decimal.TryParse(RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;
            }

            // The cast throws for numbers that decimal cannot hold. As a double, decimal.MaxValue is rounded up,
            // so it is the first one that does not fit.
            return InnerField.NumberValue is { } number && Math.Abs(number) < (double)decimal.MaxValue
                ? (decimal)number
                : null;
        }
    }

    /// <summary>Gets a value indicating whether the field has no usable number.</summary>
    public override bool IsEmpty => Value is null;

    /// <summary>Gets the number as <see cref="decimal"/>, or 0 when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator decimal(NumberField? field) => field?.Value ?? default;

    /// <summary>Gets the number as <see cref="decimal"/>, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator decimal?(NumberField? field) => field?.Value;

    /// <summary>Gets the number as <see cref="double"/>, or 0 when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator double(NumberField? field) => ((double?)field?.Value) ?? default;

    /// <summary>Gets the number as <see cref="double"/>, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator double?(NumberField? field) => (double?)field?.Value;

    /// <summary>Gets the number as <see cref="float"/>, or 0 when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator float(NumberField? field) => ((float?)field?.Value) ?? default;

    /// <summary>Gets the number as <see cref="float"/>, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator float?(NumberField? field) => (float?)field?.Value;
}
