using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi;
using Glass.Mapper.Sc;
using Glass.Mapper.Sc.Configuration;
using Glass.Mapper.Sc.Configuration.Attributes;
using Sitecore.Data;
using Item = Sitecore.Data.Items.Item;

namespace Axlis.ORM.Bridge.GlassMapper.Samples
{
    /// <summary>What the base class of a project usually gets from Glass Mapper.</summary>
    public interface ILegacyBase
    {
        [SitecoreId]
        ID? Id { get; }

        [SitecoreInfo(SitecoreInfoType.Name)]
        string? Name { get; }

        [SitecoreInfo(SitecoreInfoType.DisplayName)]
        string? DisplayName { get; }

        [SitecoreInfo(SitecoreInfoType.TemplateName)]
        string? Template { get; }

        [SitecoreInfo(SitecoreInfoType.TemplateId)]
        ID? TemplateId { get; }

        [SitecoreInfo(SitecoreInfoType.Version)]
        int Version { get; }

        [SitecoreChildren(InferType = true)]
        IEnumerable<ILegacyBase>? Children { get; }

        [SitecoreItem]
        Item? SitecoreItem { get; }

        [SitecoreParent]
        Item? Parent { get; }
    }
}

// The base class and a model before the conversion.
namespace Axlis.ORM.Bridge.GlassMapper.Samples.Before
{
    public abstract class LegacyBase : ILegacyBase
    {
        [SitecoreId]
        public virtual ID? Id { get; set; }

        [SitecoreInfo(SitecoreInfoType.Name)]
        public virtual string? Name { get; set; }

        [SitecoreInfo(SitecoreInfoType.DisplayName)]
        public virtual string? DisplayName { get; set; }

        [SitecoreInfo(SitecoreInfoType.TemplateName)]
        public virtual string? Template { get; set; }

        [SitecoreInfo(SitecoreInfoType.TemplateId)]
        public virtual ID? TemplateId { get; set; }

        [SitecoreInfo(SitecoreInfoType.Version)]
        public virtual int Version { get; set; }

        [SitecoreChildren(InferType = true)]
        public virtual IEnumerable<ILegacyBase>? Children { get; set; }

        [SitecoreItem]
        public virtual Item? SitecoreItem { get; set; }

        [SitecoreParent]
        public virtual Item? Parent { get; set; }
    }

    public class LegacyPage : LegacyBase
    {
    }
}

// The same after the conversion. The base class is the example in the README of Axlis.Cli.
namespace Axlis.ORM.Bridge.GlassMapper.Samples.After
{
    public abstract class ConvertedBase : ExtendedItem, ILegacyBase
    {
        public new virtual ID? Id
        {
            get => TryGetOverride(out ID? value) ? value : SitecoreItem?.ID;
            set => SetOverride(value);
        }

        public new virtual string? Name
        {
            get => TryGetOverride(out string? value) ? value : base.Name;
            set => SetOverride(value);
        }

        public virtual string? DisplayName
        {
            get => TryGetOverride(out string? value) ? value : SitecoreItem?.DisplayName;
            set => SetOverride(value);
        }

        public virtual string? Template
        {
            get => TryGetOverride(out string? value) ? value : SitecoreItem?.TemplateName;
            set => SetOverride(value);
        }

        public virtual ID? TemplateId
        {
            get => TryGetOverride(out ID? value) ? value : SitecoreItem?.TemplateID;
            set => SetOverride(value);
        }

        public virtual int Version
        {
            get => TryGetOverride(out int value) ? value : SitecoreItem?.Version.Number ?? 0;
            set => SetOverride(value);
        }

        public virtual IEnumerable<ILegacyBase>? Children
        {
            get
            {
                if (TryGetOverride(out IEnumerable<ILegacyBase>? value))
                {
                    return value;
                }

                var item = SitecoreItem;
                if (item == null)
                {
                    return Enumerable.Empty<ILegacyBase>();
                }

                // Glass Mapper makes the children, because they can be classes that are not converted yet. Use InferType
                // only if your old attribute had it. The service is not disposed: the children load through it later.
                var service = new SitecoreService(item.Database);
                value = item.Children
                    .Select(child => service.GetItem<ILegacyBase>(new GetItemByItemOptions(child) { InferType = true }))
                    .Where(child => child != null)
                    .ToList();
                SetOverride(value);
                return value;
            }

            set => SetOverride(value);
        }

        public virtual Item? SitecoreItem
        {
            get => TryGetOverride(out Item? value) ? value : SitecoreApiItemSource.Unwrap(this);
            set => SetOverride(value);
        }

        public virtual Item? Parent
        {
            get => TryGetOverride(out Item? value) ? value : SitecoreItem?.Parent;
            set => SetOverride(value);
        }
    }

    public class LegacyPage : ConvertedBase
    {
    }

    /// <summary>A converted class for some of the children, so that InferType has to find it.</summary>
    [SitecoreTemplate(Ids.SlideTemplate)]
    public class ChildSlide : ConvertedBase
    {
    }
}
