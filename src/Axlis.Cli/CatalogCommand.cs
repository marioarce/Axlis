using System.Text;
using Axlis.Migration.Catalog;

namespace Axlis.Cli;

/// <summary>Writes the template catalog from the serialized items of a project.</summary>
internal static class CatalogCommand
{
    public const string DefaultName = "templates.json";

    private static readonly Guid StandardTemplate = new("1930bbeb-7805-471a-a3be-4858ac7cf696");

    /// <summary>Reads the items of a folder and writes the catalog. Without a template it writes nothing.</summary>
    public static string Write(string folder, string file, CancellationToken cancellationToken)
    {
        RequireCatalogOrNoFile(file);
        var catalog = new SerializedItemsSource(folder).ReadAsync(cancellationToken).GetAwaiter().GetResult();
        if (catalog.Templates.Count == 0)
        {
            throw new CommandException($"'{folder}' has no serialized templates, so nothing is written.");
        }

        catalog.Save(file);
        return Summarize(catalog, file);
    }

    // A wrong path must not destroy a source file.
    private static void RequireCatalogOrNoFile(string file)
    {
        if (!File.Exists(file))
        {
            return;
        }

        try
        {
            TemplateCatalog.Load(file);
        }
        catch (CatalogFormatException exception)
        {
            throw new CommandException($"'{file}' exists and is not a template catalog, so it is not replaced. {exception.Message}");
        }
    }

    private static string Summarize(TemplateCatalog catalog, string file)
    {
        var fields = catalog.Templates.SelectMany(template => template.Fields.Select(field => (Template: template, Field: field))).ToList();
        var text = new StringBuilder($"Wrote '{file}' with {Count(catalog.Templates.Count, "template")} and {Count(fields.Count, "field")}.\n");
        text.AddSection("Fields without a type", fields
            .Where(entry => entry.Field.Type.Length == 0)
            .Select(entry => $"{entry.Template.Path}: {entry.Field.Name}"));
        text.AddSection("Base templates that the folder does not have", catalog.Templates
            .SelectMany(template => template.BaseTemplateIds.Where(id => catalog.FindTemplate(id) == null).Select(id => (Id: id, template.Path)))
            .GroupBy(entry => entry.Id, entry => entry.Path)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.ToString("D"), StringComparer.Ordinal)
            .Select(group => $"{group.Key:B}{(group.Key == StandardTemplate ? ", the standard template of Sitecore" : string.Empty)}: "
                + $"used by {Count(group.Count(), "template")}, for example {group.First()}"));
        return text.ToString();
    }

    private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? string.Empty : "s")}";
}
