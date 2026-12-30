namespace Axlis.Migration.Catalog;

/// <summary>A place to read Sitecore templates from, such as serialized items.</summary>
public interface ICatalogSource
{
    /// <summary>Reads the templates.</summary>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The catalog. The same templates give an equal file, whatever the source.</returns>
    /// <exception cref="CatalogFormatException">The source has templates that cannot be in one catalog.</exception>
    Task<TemplateCatalog> ReadAsync(CancellationToken cancellationToken = default);
}
