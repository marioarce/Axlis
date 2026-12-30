namespace Axlis.ORM.GraphQL.Transport;

/// <summary>Reads the options that have a value for each site. Site names match in any letter case.</summary>
internal static class SiteOptions
{
    /// <summary>Finds a site in <see cref="AxlisGraphQLOptions.SiteEndpoints"/>.</summary>
    /// <param name="options">The options.</param>
    /// <param name="site">The site name.</param>
    /// <returns>The name as it is written in the options, or <c>null</c> if the site has no endpoint of its own.</returns>
    public static string? FindSiteName(this AxlisGraphQLOptions options, string site)
        => options.SiteEndpoints?.Keys.FirstOrDefault(name => IsSame(name, site));

    /// <summary>Gets the value for a site, or <c>null</c>.</summary>
    /// <param name="values">Values by site name.</param>
    /// <param name="site">The site name.</param>
    public static string? FindValue(this Dictionary<string, string>? values, string site)
        => values?.FirstOrDefault(entry => IsSame(entry.Key, site)).Value;

    private static bool IsSame(string first, string second) => first.Equals(second, StringComparison.OrdinalIgnoreCase);
}
