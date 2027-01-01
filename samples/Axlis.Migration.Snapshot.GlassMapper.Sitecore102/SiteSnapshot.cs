using System.Diagnostics;
using System.Web.Compilation;
using Glass.Mapper.Sc;
using Sitecore.Configuration;
using Sitecore.Data;
using Sitecore.Data.Items;
using Sitecore.Globalization;
using Sitecore.Sites;

namespace Axlis.Migration.Snapshot;

/// <summary>What the page was asked for.</summary>
public sealed class SnapshotRequest
{
    public string Mapping { get; set; } = string.Empty;

    public SnapshotFile? Earlier { get; set; }

    public string Root { get; set; } = "/sitecore/content";

    public int Count { get; set; } = 20;

    public string Database { get; set; } = "web";

    public string Language { get; set; } = "en";

    public string Site { get; set; } = "website";

    public HashSet<string> OnlyModels { get; } = new(StringComparer.Ordinal);

    /// <summary>For classes that have another namespace now: this text in a model name is replaced to find the class.</summary>
    public string ReplaceFrom { get; set; } = string.Empty;

    public string ReplaceTo { get; set; } = string.Empty;
}

/// <summary>Loads the items of a site through Glass Mapper.</summary>
public sealed class SiteSnapshot
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(4);

    private readonly Stopwatch _time = Stopwatch.StartNew();

    /// <summary>The models that are not in the snapshot or have no item, with the reason.</summary>
    public List<string> NotTested { get; } = new();

    public LoadedClasses Classes { get; } = new();

    public SnapshotFile Take(SnapshotRequest request)
    {
        var earlier = request.Earlier;
        var databaseName = earlier?.Database ?? request.Database;
        var languageName = earlier?.Language ?? request.Language;
        var siteName = earlier?.Site ?? request.Site;
        var database = Factory.GetDatabase(databaseName);
        var language = Sitecore.Globalization.Language.Parse(languageName);
        var site = Factory.GetSite(siteName)
            ?? throw new InvalidOperationException($"There is no site with the name {siteName}.");

        var file = new SnapshotFile
        {
            Sitecore = Sitecore.Configuration.About.GetVersionNumber(true),
            GlassMapper = typeof(SitecoreService).Assembly.GetName().Version.ToString(),
            Database = databaseName,
            Language = languageName,
            Site = siteName,
        };

        using (new SiteContextSwitcher(site))
        using (new DatabaseSwitcher(database))
        using (new LanguageSwitcher(language))
        {
            var models = GetModels(request);
            if (models.Count == 0)
            {
                throw NoModel(earlier == null ? "Check the mapping file and the models you named." : "The earlier snapshot has no model.");
            }

            var classNames = Classes.Replace(models.Select(model => model.Name).ToList(), request.ReplaceFrom, request.ReplaceTo);
            var items = earlier == null ? ChooseItems(request, database, language, models) : null;

            // Not disposed: Glass Mapper loads models inside models later, and uses the service for it.
            var service = new SitecoreService(database);
            var assemblies = BuildManager.GetReferencedAssemblies().Cast<System.Reflection.Assembly>().ToList();
            foreach (var ((name, templateId), loadedName) in models.Zip(classNames, (model, className) => (model, className)))
            {
                var type = FindType(assemblies, loadedName);
                if (type == null)
                {
                    NotTested.Add($"{name}: there is no class {loadedName} on the site.");
                    continue;
                }

                Classes.Add(name, type);
                var model = new SnapshotModel(name, templateId);
                var before = earlier?.Models.First(entry => entry.Model == name).Items.ToDictionary(item => item.Id);
                foreach (var id in before?.Keys.ToList() ?? items![templateId])
                {
                    if (_time.Elapsed > TimeLimit)
                    {
                        throw new TimeoutException(
                            $"Stopped after {TimeLimit.TotalMinutes} minutes, at the model {name}. Take fewer items, or the models in parts.");
                    }

                    var item = database.GetItem(new ID(id), language);
                    SortedDictionary<string, Node>? properties = null;
                    if (item != null)
                    {
                        properties = Load(service, type, id, language, before?[id].Properties);
                    }

                    // An item that is gone since the earlier snapshot keeps its path, because the file needs one.
                    model.Items.Add(new SnapshotItem(id, item?.Paths.FullPath ?? before?[id].Path, properties));
                }

                if (model.Items.Count == 0)
                {
                    NotTested.Add($"{name}: no item with its template below {request.Root}.");
                }

                file.Models.Add(model);
            }
        }

        if (file.Models.All(model => model.Items.Count == 0))
        {
            throw NoModel(string.Empty);
        }

        return file;
    }

    private InvalidOperationException NoModel(string hint)
        => new(string.Join(" ", new[] { "No model was loaded.", hint }.Concat(NotTested).Where(part => part.Length > 0)));

    private static SortedDictionary<string, Node>? Load(
        ISitecoreService service, Type type, Guid id, Language language, SortedDictionary<string, Node>? earlier)
    {
        try
        {
            var options = new GetItemByIdOptions(id)
            {
                Type = type,
                Language = language,
                Cache = Glass.Mapper.Configuration.Cache.Disabled,
            };
            var model = service.GetItem(options);
            return model == null ? null : ValueReader.ReadModel(model, id, earlier);
        }
        catch (Exception ex)
        {
            // Glass Mapper cannot create the model. That is a result, not a reason to stop.
            return new SortedDictionary<string, Node>(StringComparer.Ordinal)
            {
                ["(loading the model)"] = Node.Failed($"{ex.GetType().Name}: {ex.Message}"),
            };
        }
    }

    private List<(string Name, Guid TemplateId)> GetModels(SnapshotRequest request)
    {
        if (request.Earlier is { } earlier)
        {
            return earlier.Models.Select(model => (model.Model, model.TemplateId)).ToList();
        }

        var models = new List<(string, Guid)>();
        foreach (var (name, templateId) in SnapshotJson.ReadMapping(request.Mapping))
        {
            if (request.OnlyModels.Count > 0 && !request.OnlyModels.Contains(name))
            {
                continue;
            }

            if (templateId is { } template)
            {
                models.Add((name, template));
            }
            else
            {
                NotTested.Add($"{name}: the mapping file has no template for it.");
            }
        }

        return models;
    }

    /// <summary>Goes through the tree once, for all templates.</summary>
    private Dictionary<Guid, IReadOnlyList<Guid>> ChooseItems(
        SnapshotRequest request, Database database, Language language, List<(string Name, Guid TemplateId)> models)
    {
        var found = models.Select(model => model.TemplateId).Distinct()
            .ToDictionary(template => template, _ => new List<(Guid, int)>());
        var open = new Stack<Item>();
        open.Push(database.GetItem(request.Root, language)
            ?? throw new InvalidOperationException($"There is no item {request.Root} in {database.Name}."));

        while (open.Count > 0)
        {
            if (_time.Elapsed > TimeLimit)
            {
                throw new TimeoutException(
                    $"Stopped after {TimeLimit.TotalMinutes} minutes, while looking for items. Choose a root further down.");
            }

            var item = open.Pop();
            if (found.TryGetValue(item.TemplateID.Guid, out var items) && item.Versions.Count > 0)
            {
                item.Fields.ReadAll();
                items.Add((item.ID.Guid, item.Fields.Count(field => !field.Name.StartsWith("__", StringComparison.Ordinal) && field.Value.Length > 0)));
            }

            foreach (Item child in item.Children)
            {
                open.Push(child);
            }
        }

        return found.ToDictionary(entry => entry.Key, entry => ItemChoice.Choose(entry.Value, request.Count));
    }

    /// <summary>Finds a class or interface of the site by its name as a mapping file has it.</summary>
    private static Type? FindType(IReadOnlyList<System.Reflection.Assembly> assemblies, string name)
    {
        // A nested class has dots in a mapping file and plus signs in .NET.
        for (var candidate = name; ;)
        {
            var type = assemblies.Select(assembly => assembly.GetType(candidate)).FirstOrDefault(found => found != null);
            var dot = candidate.LastIndexOf('.');
            if (type != null || dot < 0)
            {
                return type;
            }

            candidate = candidate.Substring(0, dot) + "+" + candidate.Substring(dot + 1);
        }
    }
}
