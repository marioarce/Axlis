using System.Globalization;

namespace Axlis.ORM.SitecoreApi.Rules;

/// <summary>Converts values to the form that the fields and items of <c>Axlis.ORM.Core</c> have.</summary>
internal static class Values
{
    /// <summary>Returns an ID in the format that the GraphQL source asks for.</summary>
    public static string Id(Guid id) => id.ToString("D").ToUpperInvariant();

    /// <summary>
    /// Returns the ID in a text, or <c>null</c> if the text is a path. Sitecore itself does not accept the form
    /// without dashes, which headless code often uses.
    /// </summary>
    public static Guid? ParseId(string? idOrPath) => Guid.TryParse(idOrPath, out var id) ? id : null;

    /// <summary>Returns the whole number of a text such as <c>300</c> or <c>300px</c>, or <c>null</c>.</summary>
    public static int? Pixels(string? text)
    {
        var number = text?.Trim() ?? string.Empty;
        if (number.EndsWith("px", StringComparison.OrdinalIgnoreCase))
        {
            number = number.Substring(0, number.Length - 2);
        }

        return int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pixels) ? pixels : null;
    }

    /// <summary>Returns a file size, or <c>null</c> if there is none or it does not fit.</summary>
    public static int? FileSize(long bytes) => bytes is > 0 and <= int.MaxValue ? (int)bytes : null;

    /// <summary>Returns <c>null</c> for an empty text.</summary>
    public static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
