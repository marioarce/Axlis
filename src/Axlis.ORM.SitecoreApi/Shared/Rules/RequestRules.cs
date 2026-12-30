using Axlis.ORM.Services;

namespace Axlis.ORM.SitecoreApi.Rules;

/// <summary>Fills the parts of an <see cref="ItemRequest"/> that are not set.</summary>
internal static class RequestRules
{
    /// <summary>Returns the request with a database and a language, and with a site if there is one.</summary>
    /// <exception cref="ArgumentException">The request names something that does not exist.</exception>
    /// <exception cref="InvalidOperationException">A part is not set, and there is no current one.</exception>
    public static ItemRequest Resolve(ItemRequest request, ICurrentState current)
    {
        if (request.Version < 1)
        {
            throw new ArgumentException($"The version {request.Version} is not valid. The first one is 1.", nameof(request));
        }

        return new ItemRequest(request.IdOrPath)
        {
            // There is no fallback to a fixed name: the wrong database or language would look like missing content.
            Database = Find(request.Database, current.FindDatabase, nameof(request.Database))
                ?? current.Database
                ?? throw NoContext(nameof(request.Database)),
            Language = Find(request.Language, current.FindLanguage, nameof(request.Language))
                ?? current.Language
                ?? throw NoContext(nameof(request.Language)),
            Site = Find(request.Site, current.FindSite, nameof(request.Site)) ?? current.Site,
            Version = request.Version,
            Shape = request.Shape
        };
    }

    private static string? Find(string? name, Func<string, string?> find, string part)
        => string.IsNullOrWhiteSpace(name)
            ? null
            : find(name!.Trim())
                ?? throw new ArgumentException($"The {part.ToLowerInvariant()} '{name}' does not exist.", "request");

    private static InvalidOperationException NoContext(string part)
        => new($"There is no Sitecore context to take the {part.ToLowerInvariant()} from. Set {nameof(ItemRequest)}.{part}.");
}
