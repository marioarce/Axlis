using Sitecore.Data;
using Sitecore.Globalization;
using Sitecore.Security.Accounts;
using Sitecore.Sites;
using Context = Sitecore.Context;

namespace Axlis.ORM.SitecoreApi;

/// <summary>
/// The user, site, language and database that an item was read with. Parts of the item can be read later, on
/// another thread or after a switch, and must give the same result then.
/// </summary>
/// <remarks>
/// The user decides what can be read. The site decides about addresses and language fallback. Links in rich text
/// are resolved in the current language and database.
/// </remarks>
internal sealed class ReadContext(User? user, SiteContext? site, Language language, Database database)
{
    /// <summary>Gets the language of the item.</summary>
    public Language Language { get; } = language;

    /// <summary>Gets the database of the item.</summary>
    public Database Database { get; } = database;

    /// <summary>Returns the context with the current user, for a site, language and database.</summary>
    public static ReadContext Create(SiteContext? site, Language language, Database database)
        => new(Context.User, site, language, database);

    /// <summary>Returns this context with another database.</summary>
    public ReadContext In(Database other) => new(user, site, Language, other);

    /// <summary>Runs a function in this context. It switches only what is different, which is normally nothing.</summary>
    public T Run<T>(Func<T> read)
    {
        var isOtherSite = site != null && !IsSame(site.Name, Context.Site?.Name);

        // The language comes before the site, and is switched with every switch of the site. Context.Language has no
        // value until it is read, and then takes the one of the current site and keeps it for the request. After a
        // switch of the site first, the rest of the request could get the language of the other site.
        using (user == null || IsSame(user.Name, Context.User?.Name) ? null : new UserSwitcher(user))
        using (!isOtherSite && IsSame(Language.Name, Context.Language?.Name) ? null : new LanguageSwitcher(Language))
        using (isOtherSite ? new SiteContextSwitcher(site) : null)
        using (IsSame(Database.Name, Context.Database?.Name) ? null : new DatabaseSwitcher(Database))
        {
            return read();
        }
    }

    private static bool IsSame(string? kept, string? current)
        => string.Equals(kept, current, StringComparison.OrdinalIgnoreCase);
}
