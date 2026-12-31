namespace Axlis.Migration.Catalog;

/// <summary>
/// The Sitecore templates of a project. It cannot change after it is created, and the same templates always
/// give the same file.
/// </summary>
public sealed class TemplateCatalog
{
    private readonly Dictionary<Guid, CatalogTemplate> _templatesById = [];

    /// <summary>
    /// The ID of the standard template of Sitecore, the base of nearly every template. Its fields start with
    /// <c>__</c>, and an export of the templates of a project usually lacks it.
    /// </summary>
    public static Guid StandardTemplateId { get; } = new("1930bbeb-7805-471a-a3be-4858ac7cf696");

    /// <summary>Creates a catalog from templates in any order.</summary>
    /// <param name="templates">The templates, with only the fields that each one defines itself.</param>
    /// <exception cref="CatalogFormatException">An ID appears twice, or a value is missing.</exception>
    public TemplateCatalog(IEnumerable<CatalogTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);

        var sorted = new List<CatalogTemplate>();
        var fieldOwners = new Dictionary<Guid, CatalogTemplate>();
        foreach (var template in templates)
        {
            Validate(template);
            if (!_templatesById.TryAdd(template.Id, template))
            {
                throw new CatalogFormatException(
                    $"Template ID {template.Id} appears twice: '{_templatesById[template.Id].Path}' and '{template.Path}'.");
            }

            foreach (var field in template.Fields)
            {
                Validate(field, template);
                if (!fieldOwners.TryAdd(field.Id, template))
                {
                    throw new CatalogFormatException(
                        $"Field ID {field.Id} appears twice: in '{fieldOwners[field.Id].Path}' and in '{template.Path}'.");
                }
            }

            var copy = new CatalogTemplate
            {
                Id = template.Id,
                Name = template.Name,
                Path = template.Path,
                BaseTemplateIds = Array.AsReadOnly(template.BaseTemplateIds.ToArray()),
                Fields = Array.AsReadOnly(template.Fields
                    .OrderBy(field => field.Section, StringComparer.Ordinal)
                    .ThenBy(field => field.Name, StringComparer.Ordinal)
                    .ThenBy(field => field.Id.ToString("D"), StringComparer.Ordinal)
                    .ToArray()),
            };
            _templatesById[template.Id] = copy;
            sorted.Add(copy);
        }

        Templates = Array.AsReadOnly(sorted
            .OrderBy(template => template.Path, StringComparer.Ordinal)
            .ThenBy(template => template.Id.ToString("D"), StringComparer.Ordinal)
            .ToArray());
    }

    /// <summary>All templates, sorted by path and then by ID.</summary>
    public IReadOnlyList<CatalogTemplate> Templates { get; }

    /// <summary>Reads a catalog file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="CatalogFormatException">The content is not a valid catalog.</exception>
    public static TemplateCatalog Load(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (CatalogFormatException exception)
        {
            throw new CatalogFormatException($"{path}: {exception.Message}", exception);
        }
    }

    /// <summary>Reads a catalog from its JSON text.</summary>
    /// <param name="json">The JSON text.</param>
    /// <exception cref="CatalogFormatException">The text is not a valid catalog.</exception>
    public static TemplateCatalog Parse(string json) => new(CatalogJson.Read(json));

    /// <summary>Writes the catalog to a file, and replaces the file if it exists.</summary>
    /// <param name="path">The path of the file.</param>
    public void Save(string path) => File.WriteAllText(path, ToJson());

    /// <summary>Gets the JSON text of the catalog, the same as in the file.</summary>
    public string ToJson() => CatalogJson.Write(Templates);

    /// <summary>Finds a template by its ID.</summary>
    /// <param name="id">The ID of the template.</param>
    /// <returns>The template, or <c>null</c> when the catalog does not have it.</returns>
    public CatalogTemplate? FindTemplate(Guid id) => _templatesById.GetValueOrDefault(id);

    /// <summary>
    /// Gets the fields of a template and of all its base templates. The template's own fields come first, then
    /// those of each base template in order. Fields of base templates that the catalog does not have are not in
    /// the list: see <see cref="GetMissingBaseTemplateIds"/>.
    /// </summary>
    /// <param name="templateId">The ID of a template in the catalog.</param>
    /// <exception cref="ArgumentException">The catalog does not have the template.</exception>
    public IReadOnlyList<CatalogField> GetAllFields(Guid templateId)
        => Walk(templateId).Templates.SelectMany(template => template.Fields).ToList();

    /// <summary>Gets the IDs of the direct and inherited base templates that the catalog does not have.</summary>
    /// <param name="templateId">The ID of a template in the catalog.</param>
    /// <exception cref="ArgumentException">The catalog does not have the template.</exception>
    public IReadOnlyList<Guid> GetMissingBaseTemplateIds(Guid templateId) => Walk(templateId).MissingIds;

    /// <summary>
    /// Whether fields that a project defines can be missing from <see cref="GetAllFields"/>. That is so when a
    /// base template is missing that is not the standard template and is not reached only through it.
    /// </summary>
    internal bool IsIncomplete(Guid templateId) => Walk(templateId, StandardTemplateId).MissingIds.Count > 0;

    // Visits every template once, so circular and repeated base templates end.
    // The base template 'end' and what is only behind it are not followed and not listed as missing.
    private (List<CatalogTemplate> Templates, List<Guid> MissingIds) Walk(Guid templateId, Guid? end = null)
    {
        if (!_templatesById.ContainsKey(templateId))
        {
            throw new ArgumentException($"The catalog has no template with ID {templateId}.", nameof(templateId));
        }

        var found = new List<CatalogTemplate>();
        var missing = new List<Guid>();
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>([templateId]);
        while (pending.TryPop(out var id))
        {
            if (!visited.Add(id) || (id == end && id != templateId))
            {
                continue;
            }

            if (!_templatesById.TryGetValue(id, out var template))
            {
                missing.Add(id);
                continue;
            }

            found.Add(template);
            foreach (var baseId in template.BaseTemplateIds.Reverse())
            {
                pending.Push(baseId);
            }
        }

        return (found, missing);
    }

    private static void Validate(CatalogTemplate? template)
    {
        if (template is null)
        {
            throw new CatalogFormatException("The list of templates has an empty entry.");
        }

        var owner = $"Template {template.Id}";
        RequireId(template.Id, $"Template '{template.Path}'");
        RequireText(template.Name, "name", owner);
        RequireText(template.Path, "path", owner);
        if (template.BaseTemplateIds is null)
        {
            throw new CatalogFormatException($"{owner} has no list of base templates.");
        }

        if (template.Fields is null)
        {
            throw new CatalogFormatException($"{owner} has no list of fields.");
        }
    }

    private static void Validate(CatalogField? field, CatalogTemplate template)
    {
        if (field is null)
        {
            throw new CatalogFormatException($"The list of fields of '{template.Path}' has an empty entry.");
        }

        var owner = $"Field {field.Id} of '{template.Path}'";
        RequireId(field.Id, $"Field '{field.Name}' of '{template.Path}'");
        RequireText(field.Name, "name", owner);
        if (field.Type != string.Empty)
        {
            RequireText(field.Type, "type", owner);
        }

        RequireText(field.Section, "section", owner);
    }

    private static void RequireId(Guid id, string owner)
    {
        if (id == Guid.Empty)
        {
            throw new CatalogFormatException($"{owner} has an empty ID.");
        }
    }

    private static void RequireText(string? value, string property, string owner)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CatalogFormatException($"{owner} has no {property}.");
        }
    }
}
