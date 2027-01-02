using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore General Link field.
/// </summary>
public class HyperlinkField : BaseField, IHyperlinkField
{
    private HyperlinkFieldValue? _cached;

    /// <param name="innerField">The raw field data.</param>
    public HyperlinkField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    public override bool IsEmpty => string.IsNullOrEmpty(InnerField.StringValue)
        && string.IsNullOrEmpty(InnerField.LinkType)
        && string.IsNullOrEmpty(InnerField.ResolvedValue);

    /// <inheritdoc/>
    /// <remarks>
    /// <c>true</c> when the link has an address. The XML that Sitecore stores is not an address, so a link that has
    /// a type and no address is not empty and has no value.
    /// </remarks>
    public override bool HasValue
    {
        get
        {
            var address = (InnerField.ResolvedValue ?? InnerField.StringValue)?.TrimStart();
            return !string.IsNullOrEmpty(address) && address![0] != '<';
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HyperlinkFieldValue.Href"/> is empty when the source has no address for the link. The text that
    /// Sitecore stores is in <see cref="BaseField.RawValue"/>.
    /// </remarks>
    public HyperlinkFieldValue? Value
    {
        get
        {
            if (IsEmpty)
            {
                return null;
            }

            return _cached ??= BuildValue();
        }
    }

    private HyperlinkFieldValue BuildValue()
    {
        return new HyperlinkFieldValue
        {
            Href = InnerField.ResolvedValue ?? InnerField.StringValue,
            Text = InnerField.Text,
            Linktype = InnerField.LinkType,
            Title = InnerField.Title,
            Target = InnerField.Target,
            Anchor = InnerField.Anchor,
            Class = InnerField.CssClass,
            Querystring = InnerField.QueryString
        };
    }
}
