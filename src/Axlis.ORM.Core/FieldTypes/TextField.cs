using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Single-Line Text or Multi-Line Text field.
/// </summary>
public class TextField : BaseField, ITextField
{
    /// <param name="innerField">The raw field data.</param>
    public TextField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    /// <remarks>Internal links in the text are replaced by addresses when the source does that. <see cref="BaseField.RawValue"/> is the original.</remarks>
    public string? Value => InnerField.ResolvedValue ?? RawValue;

    /// <inheritdoc/>
    public override bool IsEmpty => string.IsNullOrEmpty(Value);

    /// <summary>Gets the text, or <c>null</c> when there is none.</summary>
    /// <param name="field">The field, or <c>null</c>.</param>
    public static implicit operator string?(TextField? field) => field?.Value;
}
