using Axlis.Migration.Catalog;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>Made-up templates for the tests.</summary>
internal static class Samples
{
    public static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:d12}");

    public static CatalogField Field(int id, string name, string section = "Content") => new()
    {
        Id = Id(id),
        Name = name,
        Type = "Single-Line Text",
        Section = section,
        Shared = false,
        Unversioned = false,
    };

    public static CatalogTemplate Template(int id, string name, Guid[]? baseIds = null, params CatalogField[] fields) => new()
    {
        Id = Id(id),
        Name = name,
        Path = $"/sitecore/templates/Project/Sample/{name}",
        BaseTemplateIds = baseIds ?? [],
        Fields = fields,
    };
}
