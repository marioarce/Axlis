using System.Globalization;
using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Integer field.
/// </summary>
public class IntegerField : BaseField, IIntegerField
{
    /// <param name="innerField">The raw field data.</param>
    public IntegerField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    /// <remarks>Reads the raw text. Uses <see cref="ItemTemplateField.NumberValue"/> only when there is no text.</remarks>
    public int? Value
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(RawValue))
            {
                return int.TryParse(RawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;
            }

            return InnerField.NumberValue is { } number
                && number >= int.MinValue && number <= int.MaxValue && Math.Floor(number) == number
                    ? (int)number
                    : null;
        }
    }

    /// <summary>Gets a value indicating whether the field has no usable number.</summary>
    public override bool IsEmpty => Value is null;

    /// <summary>Gets the number, or 0 when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator int(IntegerField? field) => field?.Value ?? default;

    /// <summary>Gets the number, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator int?(IntegerField? field) => field?.Value;
}
