using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi.Rules;
using Sitecore.Configuration;
using Sitecore.Data;
using Sitecore.Data.Fields;
using Sitecore.Pipelines;
using Sitecore.Pipelines.RenderField;
using Sitecore.Resources.Media;
using Item = Axlis.ORM.Core.Item;
using MediaItem = Sitecore.Data.Items.MediaItem;
using SitecoreItem = Sitecore.Data.Items.Item;

namespace Axlis.ORM.SitecoreApi;

/// <summary>Reads a Sitecore field. Everything except its raw text is read when it is needed.</summary>
internal static class SitecoreFieldReader
{
    /// <summary>Returns the field. Call it in the context.</summary>
    public static ItemTemplateField Read(Field field, SitecoreItem item, ReadContext context)
    {
        // Includes the standard values, the fallback language and the values of a clone.
        var value = field.Value;

        // The wrapper comes from the configuration, where projects connect their own field types to one. An empty
        // field has nothing to read.
        var wrapper = string.IsNullOrEmpty(value) ? null : FieldTypeManager.GetField(field);
        return wrapper switch
        {
            HtmlField => Create(() => new ItemFieldValues { ResolvedValue = Render(field, item) }),
            CheckboxField checkbox => Create(() => new ItemFieldValues { BoolValue = checkbox.Checked }),
            ImageField image => Create(() => ReadImage(image)),
            FileField file => Create(() => new ItemFieldValues { Src = GetMediaUrl(file.MediaItem) }),
            LinkField link => Create(() => ReadLink(link, context), () => Wrap(link.TargetItem, context)),
            MultilistField list => Create(
                () => ReadIds(list),
                targets: () =>
                {
                    var source = GetSourceContext(field, context);
                    return SitecoreItemReader.WrapAll(list.TargetIDs.Select(id => Find(id, source)), source);
                }),
            LookupField lookup => CreateReference(() => lookup.TargetID, () => GetSourceContext(field, context)),
            ReferenceField reference => CreateReference(() => reference.TargetID, () => GetSourceContext(field, context)),
            InternalLinkField internalLink => CreateReference(() => internalLink.TargetID, () => context),
            _ => Create()
        };

        ItemTemplateField CreateReference(Func<ID?> readTarget, Func<ReadContext> getTargetContext)
            => Create(
                () => new ItemFieldValues { TargetId = FormatId(readTarget()) },
                () =>
                {
                    var targetContext = getTargetContext();
                    return Wrap(Find(readTarget(), targetContext), targetContext);
                });

        ItemTemplateField Create(
            Func<ItemFieldValues>? values = null,
            Func<Item?>? target = null,
            Func<IReadOnlyList<Item>>? targets = null)
            => new(
                Values.Id(field.ID.Guid),
                field.Name,
                value,
                field.Type,
                field.Shared,
                field.Unversioned,
                values == null ? null : () => context.Run(values),
                target == null ? null : () => context.Run(target),
                targets == null ? null : () => context.Run(targets));
    }

    // The pipeline that the controls and helpers of Sitecore use, with the steps that a project added.
    private static string Render(Field field, SitecoreItem item)
    {
        var args = new RenderFieldArgs { Item = item, FieldName = field.Name, DisableWebEdit = true };
        CorePipeline.Run("renderField", args);
        return args.Result.FirstPart + args.Result.LastPart;
    }

    private static ItemFieldValues ReadImage(ImageField image)
    {
        if (image.MediaItem is not { } target)
        {
            return new ItemFieldValues { Description = Values.NullIfEmpty(image.Alt) };
        }

        var media = new MediaItem(target);
        return new ItemFieldValues
        {
            Src = MediaManager.GetMediaUrl(media),
            Description = Values.NullIfEmpty(image.Alt),
            Width = Values.Pixels(image.Width),
            Height = Values.Pixels(image.Height),
            Title = Values.NullIfEmpty(media.Title),
            Extension = Values.NullIfEmpty(media.Extension),
            Keywords = Values.NullIfEmpty(target["Keywords"]),
            Size = Values.FileSize(media.Size)
        };
    }

    private static ItemFieldValues ReadLink(LinkField link, ReadContext context) => new()
    {
        // Never null, because the raw text is XML and would be used as the address.
        ResolvedValue = LinkAddress.Build(
            link.LinkType,
            link.Url,
            link.QueryString,
            link.Anchor,
            () => link.TargetItem is { } target ? SitecoreItemReader.GetUrl(target, context) : null),
        LinkType = Values.NullIfEmpty(link.LinkType),
        Text = Values.NullIfEmpty(link.Text),
        Title = Values.NullIfEmpty(link.Title),
        Target = Values.NullIfEmpty(link.Target),
        CssClass = Values.NullIfEmpty(link.Class),
        Anchor = LinkAddress.TrimAnchor(link.Anchor),
        QueryString = LinkAddress.TrimQuery(link.QueryString),
        TargetId = FormatId(link.TargetID)
    };

    private static ItemFieldValues ReadIds(MultilistField list)
    {
        var ids = list.TargetIDs.Select(FormatId).ToList();
        return new ItemFieldValues { TargetIds = ids, Count = ids.Count };
    }

    // Sitecore looks for the targets of lists and references in the database that the source of the field names. What
    // is read from a target later must come from that database too.
    private static ReadContext GetSourceContext(Field field, ReadContext context)
        => FieldSource.GetDatabaseName(field.Source) is { } name ? context.In(Factory.GetDatabase(name)) : context;

    private static Item? Wrap(SitecoreItem? target, ReadContext context)
        => SitecoreItemReader.HasContent(target) ? SitecoreItemReader.Wrap(target!, context) : null;

    private static SitecoreItem? Find(ID? id, ReadContext context)
        => ID.IsNullOrEmpty(id) ? null : context.Database.GetItem(id, context.Language);

    private static string? FormatId(ID? id) => ID.IsNullOrEmpty(id) ? null : Values.Id(id!.Guid);

    private static string? GetMediaUrl(SitecoreItem? media)
        => media == null ? null : MediaManager.GetMediaUrl(new MediaItem(media));
}
