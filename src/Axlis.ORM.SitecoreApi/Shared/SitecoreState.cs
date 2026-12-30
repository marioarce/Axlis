using Axlis.ORM.SitecoreApi.Rules;
using Sitecore.Configuration;
using Sitecore.Globalization;
using Sitecore.Sites;
using Context = Sitecore.Context;

namespace Axlis.ORM.SitecoreApi;

/// <summary>Reads the current values of <c>Sitecore.Context</c>, on the thread of the caller.</summary>
internal sealed class SitecoreState : ICurrentState
{
    public static readonly SitecoreState Instance = new();

    public string? Database => (Context.Database ?? Context.ContentDatabase)?.Name;

    public string? Language => Values.NullIfEmpty(Context.Language?.Name);

    public string? Site => Context.Site?.Name;

    public string? FindDatabase(string name) => Factory.GetDatabase(name, false)?.Name;

    public string? FindLanguage(string name)
        => global::Sitecore.Globalization.Language.TryParse(name, out var language) ? Values.NullIfEmpty(language?.Name) : null;

    public string? FindSite(string name) => GetSite(name)?.Name;

    /// <summary>Returns the site, or <c>null</c> if it does not exist. The current one keeps its own settings.</summary>
    public static SiteContext? GetSite(string? name)
        => name == null || string.Equals(Context.Site?.Name, name, StringComparison.OrdinalIgnoreCase)
            ? Context.Site
            : Factory.GetSite(name);
}
