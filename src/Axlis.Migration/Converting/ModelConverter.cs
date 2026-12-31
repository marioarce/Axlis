using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Converting;

/// <summary>
/// Rewrites Glass Mapper classes to <c>Axlis.ORM</c> classes. A class is converted as a whole or not at all, because a
/// property that nothing fills any more compiles and stays empty.
/// </summary>
public static class ModelConverter
{
    /// <summary>Computes the changes for some models. It writes nothing.</summary>
    /// <param name="folder">The folder with the code.</param>
    /// <param name="mapping">The mapping file.</param>
    /// <param name="catalog">The templates.</param>
    /// <param name="models">The names of the models, with their namespaces.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static ConversionResult Convert(
        string folder, MappingFile mapping, TemplateCatalog catalog, IEnumerable<string> models, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(models);

        var confirmed = mapping.Models.Where(entry => entry.State == MappingState.Confirmed).Select(entry => entry.Model);
        var code = CodeScanner.Read(folder, confirmed, cancellationToken);
        return new Conversion(folder, code, mapping, catalog).Run(models.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList());
    }
}
