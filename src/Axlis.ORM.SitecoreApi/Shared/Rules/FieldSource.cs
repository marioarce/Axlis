namespace Axlis.ORM.SitecoreApi.Rules;

/// <summary>Reads the source of a field, as it is set in the template.</summary>
internal static class FieldSource
{
    private const string DatabaseName = "databasename";

    private static readonly string[] Separators = ["&amp;", "&"];

    /// <summary>
    /// Returns the name of the database that has the items to select, or <c>null</c> if the source names none.
    /// Reads the text as Sitecore does.
    /// </summary>
    /// <param name="source">The source, for example <c>databasename=core&amp;datasource=/sitecore/content</c>.</param>
    public static string? GetDatabaseName(string? source)
    {
        var parameters = (source ?? string.Empty).Split('#')[0];
        return parameters.Substring(parameters.IndexOf('?') + 1)
            .Split(Separators, StringSplitOptions.None)
            .Select(parameter => parameter.Split('='))
            .Where(parts => parts.Length > 1 && string.Equals(parts[0], DatabaseName, StringComparison.OrdinalIgnoreCase))
            .Select(parts => Values.NullIfEmpty(parts[1]))
            .FirstOrDefault();
    }
}
