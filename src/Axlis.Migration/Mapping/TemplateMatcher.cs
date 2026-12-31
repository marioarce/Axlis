using System.Globalization;
using Axlis.Migration.Catalog;
using Axlis.Migration.Scanning;

namespace Axlis.Migration.Mapping;

/// <summary>
/// Finds the template of one model. Only complete evidence gives a match: an ID in the code, or the name together with
/// all properties. Everything else is a suggestion for a person.
/// </summary>
internal sealed class TemplateMatcher
{
    private const int MaxCandidatesByFields = 3;

    // Common endings of class names that a template name does not have.
    private static readonly string[] ClassEndings = ["Model", "ViewModel", "Item", "Template", "Datasource"];

    private readonly TemplateCatalog _catalog;
    private readonly ILookup<string, CatalogTemplate> _templatesByName;
    private readonly Dictionary<Guid, IReadOnlyList<CatalogField>> _fields;

    public TemplateMatcher(TemplateCatalog catalog)
    {
        _catalog = catalog;
        _templatesByName = catalog.Templates.ToLookup(template => Simplify(template.Name));
        _fields = catalog.Templates.ToDictionary(template => template.Id, template => catalog.GetAllFields(template.Id));
    }

    public MappedModel Match(ScannedModel model)
    {
        // Standard fields such as "__Sortorder" are usually not in a catalog.
        var properties = model.Fields.Where(field => !(field.FieldName ?? field.Property).StartsWith("__", StringComparison.Ordinal)).ToList();
        var sameName = FindByName(GetTemplateName(model), out var isExactName);
        if (model.TemplateId != null)
        {
            return MatchById(model, model.TemplateId, Rank(sameName, properties));
        }

        return sameName.Count switch
        {
            0 => SuggestByFields(model, properties),
            1 => MatchByName(model, properties, sameName[0], isExactName),
            _ => Suggest(model, $"{sameName.Count} templates have this name.", Rank(sameName, properties)),
        };
    }

    private List<CatalogTemplate> FindByName(string name, out bool isExactName)
    {
        var found = _templatesByName[Simplify(name)].ToList();
        isExactName = found.Count > 0;
        return isExactName ? found : ClassEndings
            .Where(ending => name.Length > ending.Length && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            .SelectMany(ending => _templatesByName[Simplify(name[..^ending.Length])])
            .Distinct()
            .ToList();
    }

    private MappedModel MatchById(ScannedModel model, string text, List<TemplateCandidate> sameName)
    {
        if (!Guid.TryParse(text, CultureInfo.InvariantCulture, out var id))
        {
            return Suggest(
                model, $"The code has the template ID '{text}', which is not an ID, or has its value outside this folder.", sameName);
        }

        return _catalog.FindTemplate(id) is { } template
            ? Matched(model, template, "The code has the ID of the template.")
            : Suggest(model, $"The code has the template ID {id:D}, but the catalog does not have this template.");
    }

    private MappedModel MatchByName(ScannedModel model, List<ScannedField> properties, CatalogTemplate template, bool isExactName)
    {
        var start = isExactName ? "The name is the same" : "The name is the same without the ending of the class name";
        var candidates = Rank([template], properties);
        var missing = properties.Where(property => !IsField(property, template)).ToList();
        if (missing.Count > 0)
        {
            var names = string.Join(", ", missing.Select(property => Describe(property, template)));
            // A field of Sitecore itself is in the standard template, so for it that template counts too.
            var isStandard = missing.Any(property => (property.FieldName ?? property.Property).StartsWith("__", StringComparison.Ordinal));
            var hint = (isStandard ? _catalog.GetMissingBaseTemplateIds(template.Id).Count > 0 : _catalog.IsIncomplete(template.Id))
                ? " The catalog does not have all base templates of this template."
                : string.Empty;
            return Suggest(model, $"{start}, but these properties are not fields of the template: {names}.{hint}", candidates);
        }

        if (properties.Count == 0)
        {
            return Suggest(model, $"{start}, but the model has no properties that read a field.", candidates);
        }

        if (model.HasUnknownBase)
        {
            return Suggest(model, $"{start}, but a base type of the model is not in this folder and can have more properties.", candidates);
        }

        var all = properties.Count == 1 ? "the only property is a field" : $"all {properties.Count} properties are fields";
        return isExactName
            ? Matched(model, template, $"{start}, and {all} of the template.")
            : Suggest(model, $"{start}, and {all} of the template.", candidates);
    }

    // Many templates have fields such as "Title", so fields alone never give a match.
    private MappedModel SuggestByFields(ScannedModel model, List<ScannedField> properties)
    {
        if (properties.Count == 0)
        {
            return Unmatched(model, "No template has this name, and the model has no properties that read a field.");
        }

        var candidates = Rank(_catalog.Templates, properties).Where(candidate => candidate.Fields * 2 >= properties.Count).ToList();
        if (candidates.Count == 0)
        {
            return Unmatched(model, "No template has this name or at least half of the properties.");
        }

        var count = candidates.Count == 1 ? "One template has" : $"{candidates.Count} templates have";
        var limit = candidates.Count > MaxCandidatesByFields ? $" The best {MaxCandidatesByFields} are listed." : string.Empty;
        return Suggest(
            model,
            $"No template has this name. {count} at least half of the properties.{limit}",
            candidates.Take(MaxCandidatesByFields).ToList());
    }

    // With the same number of matching fields, the template with fewer other fields fits better.
    private List<TemplateCandidate> Rank(IEnumerable<CatalogTemplate> templates, List<ScannedField> properties)
        => templates
            .Select(template => new TemplateCandidate(
                template.Id, template.Path, properties.Count(property => IsField(property, template)), properties.Count))
            .OrderByDescending(candidate => candidate.Fields)
            .ThenBy(candidate => _fields[candidate.TemplateId].Count)
            .ThenBy(candidate => candidate.Template, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.TemplateId.ToString("D"), StringComparer.Ordinal)
            .ToList();

    private bool IsField(ScannedField property, CatalogTemplate template)
        => _fields[template.Id].Any(field =>
            property.FieldId != null
                ? Guid.TryParse(property.FieldId, CultureInfo.InvariantCulture, out var id) && field.Id == id
                : field.Name.Equals(property.FieldName ?? property.Property, StringComparison.OrdinalIgnoreCase));

    // Glass Mapper does not fill "MainTitle" from the field "Main Title" by itself, but the hint helps a person.
    private string Describe(ScannedField property, CatalogTemplate template)
    {
        var name = property.FieldName ?? property.Property;
        var similar = property.FieldId != null ? null : _fields[template.Id].FirstOrDefault(field => Simplify(field.Name) == Simplify(name));
        return similar == null ? property.Property : $"{property.Property} (the template has '{similar.Name}')";
    }

    private static MappedModel Matched(ScannedModel model, CatalogTemplate template, string reason) => new()
    {
        Model = model.Name,
        TemplateId = template.Id,
        Template = template.Path,
        State = MappingState.Matched,
        Reason = reason,
    };

    private static MappedModel Suggest(ScannedModel model, string reason, IReadOnlyList<TemplateCandidate>? candidates = null) => new()
    {
        Model = model.Name,
        State = MappingState.Suggested,
        Reason = reason,
        Candidates = candidates ?? [],
    };

    private static MappedModel Unmatched(ScannedModel model, string reason) => new()
    {
        Model = model.Name,
        State = MappingState.Unmatched,
        Reason = reason,
    };

    // "Site.Models.IBanner" gives "Banner".
    private static string GetTemplateName(ScannedModel model)
    {
        var name = model.Name.Split('<')[0];
        name = name[(name.LastIndexOf('.') + 1)..];
        return model.IsInterface && name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) ? name[1..] : name;
    }

    private static string Simplify(string name) => string.Concat(name.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
