using Axlis.ORM.Core;
using Axlis.ORM.Services;

namespace Axlis.ORM.Contracts;

/// <content>Checks for items, parents, children, languages and versions.</content>
public sealed partial class ItemSourceContract
{
    private const string MissingId = "{3F0C5B0E-6A5D-4B7E-9C7A-1D2E3F4A5B6C}";

    private string MissingPath => $"{_settings.Item.TrimEnd('/')}/{MissingId.Trim('{', '}')}";

    private async Task ItemHasItsData()
    {
        var item = await GetAsync(Request());

        Verify.IsId(item.Id, "The ID of the item");
        Verify.HasText(item.Name, "The name");
        Verify.HasText(item.DisplayName, "The display name");
        Verify.HasText(item.Path, "The path");
        if (_settings.Item.StartsWith("/", StringComparison.Ordinal))
        {
            Verify.Equal(_settings.Item.TrimEnd('/').ToLowerInvariant(), item.Path!.ToLowerInvariant(), "The path");
        }

        Verify.True(item.Version > 0, $"The version is {item.Version}, but should be 1 or higher.");
        var template = Verify.NotNull(item.Template, "The template");
        Verify.IsId(template.TemplateId, "The ID of the template");
        Verify.HasText(template.TemplateName, "The name of the template");

        var fields = Verify.NotNull(item.Fields, "The list of fields");
        Verify.True(fields.Count > 0, "The item has no fields.");
        foreach (var field in fields)
        {
            Verify.HasText(field.FieldName, "The name of a field");
            Verify.IsId(field.FieldId, $"The ID of the field '{field.FieldName}'");
        }
    }

    private async Task ItemIsTheSameByPathAndById()
    {
        var byPath = await GetAsync(Request());
        var byId = await GetAsync(Request(byPath.Id));

        Verify.Equal(byPath.Id, byId.Id, "The ID");
        Verify.Equal(byPath.Path, byId.Path, "The path");
        Verify.Equal(byPath.Version, byId.Version, "The version");
        Verify.Equal(DescribeFields(byPath), DescribeFields(byId), "The list of fields");
    }

    private async Task MissingItemIsNull()
    {
        Verify.True(await _source.GetItemAsync(Request(MissingPath)) == null, "A path that does not exist gives an item.");
        Verify.True(await _source.GetItemAsync(Request(MissingId)) == null, "An ID that does not exist gives an item.");
        Verify.True(
            await _source.GetChildrenAsync(Request(MissingPath), null) == null,
            "The children of an item that does not exist are a page, but should be null.");
    }

    private async Task SeveralItemsKeepTheOrder()
    {
        var item = await GetAsync(Request());
        var parent = Verify.NotNull(item.Parent, "The parent");

        var items = await _source.GetItemsAsync(
        [
            Request(parent.Id),
            Request(MissingPath),
            Request(),
            Request(parent.Path, shape: ItemShape.Flat),
            Request(item.Id),
            Request(),
        ]);

        Verify.SameIds([parent.Id, null, item.Id, parent.Id, item.Id, item.Id], items.Select(found => found?.Id), "The list of IDs");
        Verify.Equal(0, (await _source.GetItemsAsync([])).Count, "The number of results without a request");
    }

    private async Task FlatItemHasTheSameFields()
    {
        var full = await GetAsync(Request());
        var flat = await GetAsync(Request(shape: ItemShape.Flat));

        Verify.Equal(full.Id, flat.Id, "The ID");
        Verify.Equal(DescribeFields(full), DescribeFields(flat), "The list of fields");
    }

    private async Task ItemHasItsParent()
    {
        var item = await GetAsync(Request());
        var parent = Verify.NotNull(item.Parent, "The parent");

        Verify.IsId(parent.Id, "The ID of the parent");
        Verify.Equal(item.Path!.Substring(0, item.Path.LastIndexOf('/')), parent.Path, "The path of the parent");
        Verify.True(parent.Fields?.Count > 0, "The parent has no fields.");
        Verify.True(parent.HasChildren, "The parent says that it has no children.");
    }

    private async Task ItemHasItsChildren()
    {
        var item = await GetAsync(Request());

        Verify.True(item.HasChildren, "The item says that it has no children. The setting 'Item' needs one with children.");
        Verify.True(item.Children?.Count > 0, "The list of children is empty.");
        foreach (var child in item.Children!)
        {
            VerifyIsChild(child, item);
            Verify.SameId(item.Id, child.Parent?.Id, $"The ID of the parent of '{child.Name}'");
        }
    }

    private async Task PagesOfChildrenAreComplete()
    {
        var item = await GetAsync(Request());
        var children = new List<IItem>();
        string? cursor = null;
        for (var number = 1; ; number++)
        {
            var page = Verify.NotNull(await _source.GetChildrenAsync(Request(), cursor), $"Page {number}");
            children.AddRange(page.Items);
            if (!page.HasNext)
            {
                break;
            }

            Verify.HasText(page.EndCursor, $"The cursor of page {number}");
            Verify.True(page.EndCursor != cursor && number < MaxPages, $"The pages do not end after page {number}.");
            cursor = page.EndCursor;
        }

        foreach (var child in children)
        {
            VerifyIsChild(child, item);
        }

        Verify.Equal(children.Count, children.Select(child => Verify.ToKey(child.Id)).Distinct().Count(), "The number of different children");
        var first = item.Children ?? [];
        Verify.SameIds(first.Select(child => child.Id), children.Take(first.Count).Select(child => child.Id), "The start of the list of children");
        if (item.AreChildrenLoaded)
        {
            Verify.Equal(first.Count, children.Count, "The number of children");
        }
    }

    private async Task ItemWithoutChildrenHasAnEmptyPage()
    {
        var request = Request(Verify.Setting(_settings.ItemWithoutChildren, nameof(_settings.ItemWithoutChildren)));
        var item = await GetAsync(request);

        Verify.True(!item.HasChildren, "The item says that it has children.");
        Verify.Equal(0, item.Children?.Count ?? 0, "The number of children");
        var page = Verify.NotNull(await _source.GetChildrenAsync(request, null), "The page");
        Verify.Equal(0, page.Items.Count, "The number of children in the page");
        Verify.True(!page.HasNext, "The empty page says that there is another one.");
    }

    private async Task ItemWithoutChildrenHasAnEmptyList()
    {
        var path = Verify.Setting(_settings.ItemWithoutChildren, nameof(_settings.ItemWithoutChildren));
        var item = await GetAsync(Request(path));

        var children = Verify.NotNull(item.Children, "The list of children");
        Verify.Equal(0, children.Count, "The number of children");
        var models = Verify.NotNull(new ContractItem(item).Axes.Children, "The list of child models");
        Verify.Equal(0, models.Count, "The number of child models");
    }

    private async Task AnotherLanguageHasOtherValues()
    {
        var language = Verify.Setting(_settings.SecondLanguage, nameof(_settings.SecondLanguage));
        var (first, second) = await VerifyOtherText(Request(language: language), "languages");
        Verify.SameId(first.Id, second.Id, "The ID");
    }

    private async Task AnotherSiteHasOtherValues()
    {
        if (!Supports(ItemSourceCapabilities.Site))
        {
            throw new ContractSkippedException("The source does not support sites.");
        }

        var site = Verify.Setting(_settings.SecondSite, nameof(_settings.SecondSite));
        await VerifyOtherText(Request(site: site), "sites");
    }

    private async Task<(Item First, Item Second)> VerifyOtherText(ItemRequest other, string kind)
    {
        var field = Verify.Setting(_settings.TextField, nameof(_settings.TextField));
        var first = await GetAsync(Request());
        var second = await GetAsync(other);
        var both = await _source.GetItemsAsync([other, Request()]);

        var firstText = first.FindField(field)?.FieldValue;
        var secondText = second.FindField(field)?.FieldValue;
        Verify.True(firstText != secondText, $"'{field}' is '{firstText}' in both {kind}.");
        Verify.Equal(secondText, (both[0] as Item)?.FindField(field)?.FieldValue, "The first of two items");
        Verify.Equal(firstText, (both[1] as Item)?.FindField(field)?.FieldValue, "The second of two items");
        return (first, second);
    }

    private async Task ItemWithoutVersionIsNull()
    {
        var language = Verify.Setting(_settings.LanguageWithoutVersion, nameof(_settings.LanguageWithoutVersion));

        Verify.True(
            await _source.GetItemAsync(Request(language: language)) == null,
            $"The item has no version in '{language}', but the source gives an item.");
    }

    private async Task VersionCanBeAskedFor()
    {
        if (!Supports(ItemSourceCapabilities.Version))
        {
            throw new ContractSkippedException("The source does not support versions.");
        }

        var latest = await GetAsync(Request());

        Verify.Equal(latest.Version, (await GetAsync(Request(version: latest.Version))).Version, "The version");
        Verify.True(
            await _source.GetItemAsync(Request(version: latest.Version + 1)) == null,
            "A version that does not exist gives an item.");
    }

    private static void VerifyIsChild(IItem child, Item parent)
    {
        Verify.IsId(child.Id, "The ID of a child");
        Verify.Equal($"{parent.Path}/{child.Name}", child.Path, "The path of a child");
    }

    private static string DescribeFields(Item item)
        => string.Join("; ", (item.Fields ?? [])
            .Select(field => $"{field.FieldName} = {field.FieldValue}")
            .OrderBy(text => text, StringComparer.Ordinal));
}
