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

        // The classes that a person confirmed or chose are models, whatever the code shows.
        var confirmed = mapping.Models.Where(entry => entry.State == MappingState.Confirmed).Select(entry => entry.Model)
            .Concat(mapping.Implementations.Select(choice => choice.Class))
            .ToList();
        var code = CodeScanner.Read(folder, confirmed, cancellationToken);
        var names = models.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var interfaces = new InterfaceClasses(folder, code, mapping);
        interfaces.Plan(names);
        if (interfaces.Planned.Count > 0)
        {
            // The planned classes are part of the code from here on, as if they were written already.
            code = CodeScanner.Read(
                folder,
                confirmed.Concat(interfaces.Planned.Select(planned => planned.Class)),
                cancellationToken,
                interfaces.Planned.ToDictionary(planned => planned.File, planned => planned.Text, StringComparer.Ordinal));
        }

        return new Conversion(folder, code, mapping, catalog, interfaces).Run(names);
    }
}
