using Axlis.ORM.Contracts;
using Sitecore.Data.Fields;
using SitecoreItem = Sitecore.Data.Items.Item;

namespace Axlis.ORM.SitecoreApi.Samples;

/// <summary>Finds what the shared checks need, such as one filled field of each kind, with the Sitecore API.</summary>
internal sealed class ContractSettingsFinder
{
    private const string StandardFieldPrefix = "__";
    private const string StoredLink = "~/link.aspx";

    private static readonly string[] TextTypes = ["single-line text", "multi-line text", "text", "memo"];
    private static readonly string[] NumberTypes = ["number", "integer"];

    private readonly SitecoreItem _item;
    private readonly List<Field> _fields;

    private ContractSettingsFinder(SitecoreItem item)
    {
        _item = item;
        item.Fields.ReadAll();

        // The fields of the project first. The standard fields help if the item has no other field of a kind.
        _fields = item.Fields.Cast<Field>()
            .Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .OrderBy(field => field.Name.StartsWith(StandardFieldPrefix, StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>Returns the settings, or <c>null</c> if the item has no parent or no children in the current language.</summary>
    /// <param name="path">The path of the item, as the checks will ask for it.</param>
    /// <param name="item">The item.</param>
    public static ContractSettings? Find(string path, SitecoreItem item)
        => SourceChecks.HasContent(item.Parent) && item.GetChildren().Any(SourceChecks.HasContent)
            ? new ContractSettingsFinder(item).Find(path)
            : null;

    /// <summary>Returns the settings that have a value, as a text.</summary>
    public static string Describe(ContractSettings settings)
        => string.Join(", ", typeof(ContractSettings).GetProperties()
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => (property.Name, Value: (string?)property.GetValue(settings)))
            .Where(setting => !string.IsNullOrEmpty(setting.Value))
            .Select(setting => $"{setting.Name} = {setting.Value}"));

    private ContractSettings Find(string path)
    {
        var (textField, secondLanguage) = FindTranslatedText();
        return new ContractSettings
        {
            Item = path,
            ItemWithoutChildren = FindItemWithoutChildren()?.Paths.FullPath,
            SecondLanguage = secondLanguage,
            LanguageWithoutVersion = InOtherLanguages().FirstOrDefault(item => !SourceChecks.HasContent(item))?.Language.Name,
            TextField = textField,
            RichTextField = FindField<HtmlField>(html => html.Value.Contains(StoredLink)) ?? FindField<HtmlField>(_ => true),
            CheckboxField = FindField<CheckboxField>(checkbox => checkbox.Checked),
            NumberField = _fields.Find(field => NumberTypes.Contains(field.TypeKey))?.Name,
            DateField = FindField<DateField>(date => date.DateTime > DateTime.MinValue),
            ImageField = FindField<ImageField>(image => image.MediaItem != null && !string.IsNullOrWhiteSpace(image.Alt)),
            InternalLinkField = FindField<LinkField>(link => link.IsInternal && SourceChecks.HasContent(link.TargetItem)),
            ExternalLinkField = FindField<LinkField>(
                link => link.LinkType == "external" && Uri.TryCreate(link.Url, UriKind.Absolute, out _)),
            MultilistField = FindField<MultilistField>(HasSeveralItems),
            ReferenceField = FindField<LookupField>(lookup => SourceChecks.HasContent(lookup.TargetItem))
                ?? FindField<ReferenceField>(reference => SourceChecks.HasContent(reference.TargetItem)),
        };
    }

    private string? FindField<T>(Func<T, bool> matches) where T : CustomField
        => _fields.Find(field => FieldTypeManager.GetField(field) is T typed && matches(typed))?.Name;

    private static bool HasSeveralItems(MultilistField list)
    {
        var ids = list.TargetIDs;
        return ids.Length > 1 && list.GetItems().Count(SourceChecks.HasContent) == ids.Length;
    }

    private (string? Field, string? Language) FindTranslatedText()
    {
        var texts = _fields.FindAll(field => TextTypes.Contains(field.TypeKey));
        var translations = InOtherLanguages().Where(SourceChecks.HasContent).ToList();
        foreach (var field in texts)
        {
            if (translations.Find(item => item.Fields[field.ID].Value != field.Value) is { } translation)
            {
                return (field.Name, translation.Language.Name);
            }
        }

        return (texts.FirstOrDefault()?.Name, null);
    }

    private IEnumerable<SitecoreItem> InOtherLanguages()
        => _item.Database.GetLanguages()
            .Where(language => language != _item.Language)
            .Select(language => _item.Database.GetItem(_item.ID, language));

    private SitecoreItem? FindItemWithoutChildren()
    {
        var item = _item;
        while (item is { HasChildren: true })
        {
            var children = item.GetChildren().Where(SourceChecks.HasContent).ToList();
            item = children.Find(child => !child.HasChildren) ?? children.FirstOrDefault();
        }

        return item;
    }
}
