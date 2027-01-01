using System.Diagnostics;
using Axlis.ORM.Contracts;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;
using Axlis.ORM.Services;
using Sitecore.Data.Fields;
using Sitecore.Links;
using Sitecore.Resources.Media;
using Sitecore.Web.UI.WebControls;
using HyperlinkField = Axlis.ORM.Core.FieldTypes.HyperlinkField;
using ImageField = Axlis.ORM.Core.FieldTypes.ImageField;
using Item = Axlis.ORM.Core.Item;
using MultilistField = Axlis.ORM.Core.FieldTypes.MultilistField;
using SitecoreItem = Sitecore.Data.Items.Item;
using TextField = Axlis.ORM.Core.FieldTypes.TextField;

namespace Axlis.ORM.SitecoreApi.Samples;

/// <summary>Reads items with the Sitecore API and with the source, and compares them.</summary>
public sealed class SourceChecks(string? otherSite)
{
    private const int ItemsToTime = 200;
    private const int MissingVersion = 99999;

    private readonly SitecoreApiItemSource _source = new();
    private readonly List<CheckResult> _results = [];
    private string _path = string.Empty;

    /// <summary>Gets the results so far.</summary>
    public IReadOnlyList<CheckResult> Results => _results;

    /// <summary>Runs all checks with one item.</summary>
    public void Run(string path)
    {
        _path = path;
        var expected = Sitecore.Context.Database.GetItem(path);
        if (expected == null)
        {
            Add(Outcome.Failed, "Item exists", $"Not found in the database {Sitecore.Context.Database.Name}.");
            return;
        }

        Check("Item", () => Describe(expected), () => Describe(Get(path)));
        foreach (var format in new[] { "B", "D", "N" })
        {
            var id = expected.ID.Guid.ToString(format);
            Check($"Item by ID {id}", () => Describe(expected), () => Describe(Get(id)));
        }

        Check("Sitecore item of the item", () => "True", () => ReferenceEquals(expected, SitecoreApiItemSource.Unwrap(_source.Wrap(expected))).ToString());
        Check("Sitecore item of an item that was read", () => expected.Uri.ToString(), () => SitecoreApiItemSource.Unwrap(Get(path))?.Uri.ToString());
        Check("Address", () => GetUrl(expected), () => Get(path)?.Url);
        Check("Parent", () => Describe(expected.Parent), () => Describe(Get(path)?.Parent));
        Check(
            "Children",
            () => string.Join(", ", expected.GetChildren().Where(HasContent).Select(child => child.Name)),
            () => string.Join(", ", Get(path)?.Children?.Select(child => child.Name) ?? []));
        CheckFields(expected);
        CheckVersions(expected);
        CheckLanguages(expected);
        CheckErrors();
        CheckOtherThread(expected);
        CheckOtherSite(expected);
        CheckContract(expected);
        Measure(expected);
    }

    private void CheckFields(SitecoreItem expected)
    {
        var item = Get(_path)!;
        expected.Fields.ReadAll();
        var fields = expected.Fields.Cast<Field>().ToList();
        Check(
            $"Raw text of {fields.Count} fields",
            () => string.Empty,
            () => string.Join(", ", fields.Where(field => item.FindField(field.Name)?.FieldValue != field.Value).Select(field => field.Name)));

        foreach (var field in fields.Where(field => !string.IsNullOrEmpty(field.Value)))
        {
            var actual = (ItemTemplateField)item.FindField(field.Name)!;
            var name = $"{field.Name} ({field.Type})";
            switch (FieldTypeManager.GetField(field))
            {
                case HtmlField:
                    Check(name, () => Render(expected, field), () => new TextField(actual).Value);
                    break;
                case Sitecore.Data.Fields.LinkField link:
                    Check(name, link.GetFriendlyUrl, () => new HyperlinkField(actual).Value?.Href);
                    break;
                case Sitecore.Data.Fields.ImageField image:
                    Check(name, () => GetMediaUrl(image.MediaItem), () => new ImageField(actual).Value?.Sources?.Small);
                    break;
                case Sitecore.Data.Fields.MultilistField list:
                    Check(
                        name,
                        () => string.Join(", ", list.GetItems().Where(HasContent).Select(target => target.Name)),
                        () => string.Join(", ", new MultilistField(actual).As<ExtendedItem>().Select(target => target.Name)));
                    break;
                case LookupField lookup:
                    Check(name, () => ContentName(lookup.TargetItem), () => new ItemReferenceField(actual).AsItem<ExtendedItem>()?.Name);
                    break;
                case ReferenceField reference:
                    Check(name, () => ContentName(reference.TargetItem), () => new ItemReferenceField(actual).AsItem<ExtendedItem>()?.Name);
                    break;
            }
        }
    }

    private void CheckVersions(SitecoreItem expected)
    {
        var first = expected.Versions.GetVersionNumbers().FirstOrDefault()?.Number;
        if (first is { } number)
        {
            Check("First version", () => number.ToString(), () => Get(new ItemRequest(_path) { Version = number })?.Version.ToString());
        }

        Check("Version that does not exist", () => null, () => Describe(Get(new ItemRequest(_path) { Version = MissingVersion })));
    }

    private void CheckLanguages(SitecoreItem expected)
    {
        foreach (var language in expected.Database.GetLanguages())
        {
            var translated = expected.Database.GetItem(expected.ID, language);
            Check(
                $"Language {language.Name}, {translated.Versions.Count} versions, fallback: {translated.IsFallback}",
                () => HasContent(translated) ? Describe(translated) : null,
                () => Describe(Get(new ItemRequest(_path) { Language = language.Name })));
            CheckContextIsKept($"language {language.Name}", new ItemRequest(_path) { Language = language.Name });
        }
    }

    private void CheckErrors()
    {
        Check("Item that does not exist", () => null, () => Describe(Get(_path + "/axlis does not exist")));
        Check(
            "Database that does not exist",
            () => nameof(ArgumentException),
            () => _source.GetItemAsync(new ItemRequest(_path) { Database = "axlis" }).Exception?.InnerException?.GetType().Name);
        Check("Task is complete", () => "True", () => _source.GetItemAsync(new ItemRequest(_path)).IsCompleted.ToString());
    }

    // The item is made here, and its parts are read on a thread without a Sitecore context.
    private void CheckOtherThread(SitecoreItem expected)
        => Check(
            "Read later on another thread",
            () => Summarize(Get(_path)!),
            () =>
            {
                var item = Get(_path)!;
                return Task.Run(() => Summarize(item)).GetAwaiter().GetResult();
            });

    // The rest of the page must not notice that something was read in another language or on another site.
    private void CheckContextIsKept(string part, ItemRequest request)
    {
        Check(
            $"Context after a read with the {part}",
            DescribeContext,
            () =>
            {
                if (Get(request) is { } item)
                {
                    Summarize(item);
                }

                return DescribeContext();
            });

        static string DescribeContext()
            => $"{Sitecore.Context.Language.Name} {Sitecore.Context.Site.Name} {Sitecore.Context.Database.Name} {Sitecore.Context.User.Name}";
    }

    private void CheckOtherSite(SitecoreItem expected)
    {
        if (string.IsNullOrEmpty(otherSite))
        {
            Add(Outcome.Skipped, "Address on another site", "Add &site=<name> to the address of this page.");
            return;
        }

        CheckContextIsKept($"site {otherSite}", new ItemRequest(_path) { Site = otherSite });
        var site = Sitecore.Configuration.Factory.GetSite(otherSite);
        Check(
            $"Address on the site {otherSite}",
            () =>
            {
                using (new Sitecore.Sites.SiteContextSwitcher(site))
                {
                    return GetUrl(expected);
                }
            },
            () => Get(new ItemRequest(_path) { Site = otherSite })?.Url);
    }

    // The checks that every source must pass. The source never waits for anything, so the tasks are complete already.
    private void CheckContract(SitecoreItem expected)
    {
        const string prefix = "Shared: ";
        try
        {
            if (ContractSettingsFinder.Find(_path, expected) is not { } settings)
            {
                Add(Outcome.Skipped, prefix + "all checks", "Needs an item with a parent and children that have a version in this language.");
                return;
            }

            Add(Outcome.Info, prefix + "settings", ContractSettingsFinder.Describe(settings));
            foreach (var result in new ItemSourceContract(_source, settings).RunAllAsync().GetAwaiter().GetResult())
            {
                Add(ToOutcome(result.Outcome), prefix + result.Check, result.Message ?? string.Empty);
            }
        }
        catch (Exception ex)
        {
            Add(Outcome.Failed, prefix + "all checks", ex.ToString());
        }

        static Outcome ToOutcome(ContractOutcome outcome) => outcome switch
        {
            ContractOutcome.Passed => Outcome.Passed,
            ContractOutcome.Skipped => Outcome.Skipped,
            _ => Outcome.Failed
        };
    }

    private void Measure(SitecoreItem expected)
    {
        var plain = Time(() => expected.Database.GetItem(expected.ID).Fields.Cast<Field>().Sum(field => field.Value.Length));
        var source = Time(() => Get(_path)!.Fields!.Sum(field => field.FieldValue!.Length));
        Add(Outcome.Info, $"Time for {ItemsToTime} items", $"Sitecore API: {plain} ms. Source, with the raw text of all fields: {source} ms.");

        static long Time(Func<int> read)
        {
            read();
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < ItemsToTime; i++)
            {
                read();
            }

            return watch.ElapsedMilliseconds;
        }
    }

    private Item? Get(string idOrPath) => Get(new ItemRequest(idOrPath));

    private Item? Get(ItemRequest request) => (Item?)_source.GetItemAsync(request).GetAwaiter().GetResult();

    private void Check(string name, Func<string?> expected, Func<string?> actual)
    {
        try
        {
            var (left, right) = (expected() ?? string.Empty, actual() ?? string.Empty);
            var same = string.Equals(left, right, StringComparison.Ordinal);
            Add(same ? Outcome.Passed : Outcome.Failed, name, same ? string.Empty : $"Sitecore: [{left}] Source: [{right}]");
        }
        catch (Exception ex)
        {
            Add(Outcome.Failed, name, ex.ToString());
        }
    }

    private void Add(Outcome outcome, string name, string details) => _results.Add(new CheckResult(outcome, _path, name, details));

    /// <summary>Returns whether the item has a version in its language, or falls back to one.</summary>
    internal static bool HasContent(SitecoreItem? item) => item != null && (item.IsFallback || item.Versions.Count > 0);

    private static string? ContentName(SitecoreItem? item) => HasContent(item) ? item!.Name : null;

    private static string? Describe(SitecoreItem? item)
        => item == null
            ? null
            : $"{item.ID.Guid} {item.Paths.FullPath} {item.DisplayName} v{item.Version.Number} {item.TemplateName} {item.HasChildren}";

    private static string? Describe(IItem? item)
        => item == null
            ? null
            : $"{Guid.Parse(item.Id)} {item.Path} {item.DisplayName} v{item.Version} {item.Template?.TemplateName} {item.HasChildren}";

    private static string Summarize(Item item)
    {
        var texts = item.Fields!.Select(field => ((ItemTemplateField)field).ResolvedValue ?? field.FieldValue);
        var children = item.Children?.Select(child => child.Url) ?? [];
        return $"{item.Url} {Describe(item.Parent)} {string.Join(" ", children)} {string.Join(" ", texts)}";
    }

    private static string GetUrl(SitecoreItem item) => item.Paths.IsMediaItem ? GetMediaUrl(item)! : LinkManager.GetItemUrl(item);

    private static string? GetMediaUrl(SitecoreItem? item) => item == null ? null : MediaManager.GetMediaUrl(item);

    private static string Render(SitecoreItem item, Field field)
        => new FieldRenderer { Item = item, FieldName = field.Name, DisableWebEditing = true }.Render();
}
