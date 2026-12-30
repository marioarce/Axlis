using System.Text.Json;

namespace Axlis.ORM.Core.GraphQL;

/// <summary>Reads the values of a <c>LinkField</c> from its <c>jsonValue</c>.</summary>
internal static class GraphQLLinkValues
{
    private const string InnerValue = "value";

    /// <summary>Returns the values. The separate properties of the field win over the ones in <c>jsonValue</c>.</summary>
    public static ItemFieldValues Read(GraphQLFieldData field)
    {
        var json = FindObject(field.JsonValue);
        return new ItemFieldValues
        {
            ResolvedValue = GetText(json, "href") ?? GetPlainAddress(field.Value),
            LinkType = NullIfEmpty(field.LinkType) ?? GetText(json, "linktype"),
            Text = NullIfEmpty(field.Text) ?? GetText(json, "text"),
            Title = NullIfEmpty(field.Title) ?? GetText(json, "title"),
            Target = NullIfEmpty(field.Target) ?? GetText(json, "target"),
            Anchor = GetText(json, "anchor")?.TrimStart('#'),
            CssClass = GetText(json, "class"),
            QueryString = GetText(json, "querystring")?.TrimStart('?'),
            TargetId = field.TargetId
        };
    }

    // The value of a link can be the XML that Sitecore stores, which is not an address. Never returns null,
    // because the field uses its raw text as the address then.
    private static string GetPlainAddress(string? value)
        => value == null || value.TrimStart().StartsWith('<') ? string.Empty : value;

    // Some endpoints return the object itself, others put it in another "value".
    private static JsonElement? FindObject(JsonElement? json)
    {
        if (json is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }

        return element.TryGetProperty(InnerValue, out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : element;
    }

    private static string? GetText(JsonElement? json, string name)
        => json is { } element && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? NullIfEmpty(value.GetString())
            : null;

    private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
