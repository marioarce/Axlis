namespace Axlis.ORM.SitecoreApi.Rules;

/// <summary>What <see cref="RequestRules"/> needs to know about Sitecore. It has no Sitecore types, for the tests.</summary>
internal interface ICurrentState
{
    /// <summary>Gets the name of the current database, or <c>null</c> if there is none.</summary>
    string? Database { get; }

    /// <summary>Gets the name of the current language, or <c>null</c> if there is none.</summary>
    string? Language { get; }

    /// <summary>Gets the name of the current site, or <c>null</c> if there is none.</summary>
    string? Site { get; }

    /// <summary>Returns the exact name of a database, or <c>null</c> if it does not exist.</summary>
    string? FindDatabase(string name);

    /// <summary>Returns the exact name of a language, or <c>null</c> if it does not exist.</summary>
    string? FindLanguage(string name);

    /// <summary>Returns the exact name of a site, or <c>null</c> if it does not exist.</summary>
    string? FindSite(string name);
}
