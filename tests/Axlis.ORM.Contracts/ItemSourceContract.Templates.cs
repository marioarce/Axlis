using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Services;

namespace Axlis.ORM.Contracts;

/// <content>Checks for templates.</content>
public sealed partial class ItemSourceContract
{
    private const string StandardTemplateId = "{1930BBEB-7805-471A-A3BE-4858AC7CF696}";

    private async Task BaseTemplatesAreKnown()
    {
        var item = await GetAsync(Request());
        await LoadBaseTemplates([item]);

        var template = (ItemTemplate)item.Template!;
        var ids = Verify.NotNull(template.BaseTemplateIds, "The list of base templates");
        foreach (var id in ids)
        {
            Verify.IsId(id, "The ID of a base template");
        }

        Verify.True(!ids.Any(template.Equals), "The template is one of its own base templates.");
        Verify.True(
            new ExtendedItem(item).IsOfTemplate<StandardItem>(),
            "The base templates do not have the standard template. Maybe only the direct ones are known.");

        if (_source is IBaseTemplateSource source)
        {
            var answers = await source.GetBaseTemplateIdsAsync([Request(MissingPath), Request()]);
            Verify.Equal(2, answers.Count, "The number of answers for two items");
            Verify.True(answers[0] == null, "An item that does not exist has base templates.");
            Verify.True(answers[1] != null, "The second of two items has no answer.");
        }
    }

    private async Task TypedNavigationChecksTheTemplate()
    {
        var item = await GetAsync(Request());
        var parent = Verify.NotNull(item.Parent as Item, "The parent");
        var children = Verify.NotNull(item.Children, "The list of children").OfType<Item>().ToList();
        Verify.True(children.Count > 0, "The item has no children.");
        await LoadBaseTemplates([parent, .. children]);
        var axes = new ExtendedItem(item).Axes;

        Verify.Equal(children.Count, axes.GetChildren<StandardItem>().Count, "The number of children with the standard template");
        Verify.Equal(0, axes.GetChildren<UnknownItem>().Count, "The number of children with a template that does not exist");
        Verify.SameId(parent.Id, axes.ClosestParent<StandardItem>()?.Id, "The closest parent with the standard template");
        Verify.True(axes.ClosestParent<UnknownItem>() == null, "A parent has a template that does not exist.");
    }

    // An application gets the base templates from the loader of the item. Here there is only the source.
    private async Task LoadBaseTemplates(IReadOnlyList<Item> items)
    {
        if (items.All(item => item.Template is ItemTemplate { BaseTemplateIds: not null }))
        {
            return;
        }

        if (_source is not IBaseTemplateSource source)
        {
            throw new ContractSkippedException("The source does not know base templates.");
        }

        var answers = await source.GetBaseTemplateIdsAsync(items.Select(item => Request(item.Id)).ToList());
        for (var i = 0; i < items.Count; i++)
        {
            ((ItemTemplate)items[i].Template!).SetBaseTemplateIds(
                answers[i] ?? throw new ContractFailedException($"The item '{items[i].Path}' has no answer about its base templates."));
        }
    }

    [SitecoreTemplate(StandardTemplateId)]
    private sealed class StandardItem : ExtendedItem;

    [SitecoreTemplate(MissingId)]
    private sealed class UnknownItem : ExtendedItem;
}
