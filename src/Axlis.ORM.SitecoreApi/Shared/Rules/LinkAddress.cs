namespace Axlis.ORM.SitecoreApi.Rules;

/// <summary>Builds the address of a General Link.</summary>
internal static class LinkAddress
{
    /// <summary>Returns the address, or an empty text if there is none. Never <c>null</c>.</summary>
    /// <param name="linkType">The link type, for example <c>internal</c>.</param>
    /// <param name="url">The address as it is stored.</param>
    /// <param name="queryString">The query text.</param>
    /// <param name="anchor">The anchor.</param>
    /// <param name="readTargetUrl">Returns the address of the target item, or <c>null</c> if there is no target.</param>
    public static string Build(string? linkType, string? url, string? queryString, string? anchor, Func<string?> readTargetUrl)
        => linkType?.ToLowerInvariant() switch
        {
            "internal" => AddParts(readTargetUrl(), queryString, anchor),
            "media" => readTargetUrl() ?? string.Empty,
            "anchor" => TrimAnchor(anchor) is { } name ? "#" + name : string.Empty,
            _ => url ?? string.Empty
        };

    /// <summary>Returns the query text without its first character if that is a question mark or an ampersand.</summary>
    public static string? TrimQuery(string? queryString) => Trim(queryString, '?', '&');

    /// <summary>Returns the anchor without the leading #.</summary>
    public static string? TrimAnchor(string? anchor) => Trim(anchor, '#');

    private static string AddParts(string? address, string? queryString, string? anchor)
    {
        if (string.IsNullOrEmpty(address))
        {
            return string.Empty;
        }

        if (TrimQuery(queryString) is { } query)
        {
            address += (address!.Contains("?") ? "&" : "?") + query;
        }

        return TrimAnchor(anchor) is { } name ? address + "#" + name : address!;
    }

    private static string? Trim(string? text, params char[] leading)
        => text?.Trim().TrimStart(leading) is { Length: > 0 } rest ? rest : null;
}
