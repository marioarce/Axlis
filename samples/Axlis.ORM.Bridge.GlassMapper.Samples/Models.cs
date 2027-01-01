using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;
using Glass.Mapper.Sc.Fields;
using File = Glass.Mapper.Sc.Fields.File;
using GlassField = Glass.Mapper.Sc.Configuration.Attributes.SitecoreFieldAttribute;

namespace Axlis.ORM.Bridge.GlassMapper.Samples
{
    public interface ISlide
    {
        string? Heading { get; }

        bool IsActive { get; }
    }

    public interface IBanner
    {
        string? Title { get; }

        string? Body { get; }

        bool IsActive { get; }

        IEnumerable<ISlide> Slides { get; }
    }
}

// The classes of Glass Mapper, as they are before the conversion.
namespace Axlis.ORM.Bridge.GlassMapper.Samples.Before
{
    public class Style
    {
        public virtual Guid Id { get; set; }

        public virtual string? Value { get; set; }
    }

    public class Banner : IBanner
    {
        public virtual Guid Id { get; set; }

        public virtual string? Title { get; set; }

        public virtual string? Body { get; set; }

        public virtual bool IsActive { get; set; }

        public virtual Style? Style { get; set; }

        public virtual IEnumerable<ISlide> Slides { get; set; } = null!;

        public virtual Image? Image { get; set; }

        public virtual Link? Link { get; set; }
    }

    public class Slide : ISlide
    {
        public virtual string? Heading { get; set; }

        public virtual bool IsActive { get; set; }
    }

    public class GlassValues
    {
        public virtual File? File { get; set; }

        [GlassField("Style")]
        public virtual Guid StyleId { get; set; }

        public virtual Style? Style { get; set; }

        public virtual IEnumerable<Slide>? Slides { get; set; }
    }

    /// <summary>A class that is not converted yet, with a list of a class that is.</summary>
    public class BannerWithConvertedSlides
    {
        public virtual IEnumerable<After.Slide> Slides { get; set; } = null!;
    }

    public class Dates
    {
        public virtual DateTime Date { get; set; }

        public virtual DateTime? OptionalDate { get; set; }
    }

    public class SavedText
    {
        public virtual Guid Id { get; set; }

        public virtual string? Title { get; set; }

        public virtual bool IsActive { get; set; }
    }

    public class SavedRichText
    {
        public virtual Guid Id { get; set; }

        public virtual string? Body { get; set; }
    }
}

// The same classes after the conversion, in the form that "axlis migrate convert" writes.
namespace Axlis.ORM.Bridge.GlassMapper.Samples.After
{
    [SitecoreTemplate(Ids.StyleTemplate)]
    public class Style : ExtendedItem
    {
        [SitecoreField("Value")]
        public virtual string? Value
        {
            get => TryGetOverride(out string? value) ? value : GetField<TextField>("Value").Value;
            set => SetOverride(value);
        }
    }

    [SitecoreTemplate(Ids.SlideTemplate)]
    public class Slide : ExtendedItem, ISlide
    {
        [SitecoreField("Heading")]
        public virtual string? Heading
        {
            get => TryGetOverride(out string? value) ? value : GetField<TextField>("Heading").Value;
            set => SetOverride(value);
        }

        [SitecoreField("IsActive")]
        public virtual bool IsActive
        {
            get => TryGetOverride(out bool value) ? value : GetField<BooleanField>("IsActive").Value;
            set => SetOverride(value);
        }
    }

    public abstract class BannerBase : ExtendedItem
    {
        [SitecoreField("Title")]
        public virtual string? Title
        {
            get => TryGetOverride(out string? value) ? value : GetField<TextField>("Title").Value;
            set => SetOverride(value);
        }

        [SitecoreField("IsActive")]
        public virtual bool IsActive
        {
            get => TryGetOverride(out bool value) ? value : GetField<BooleanField>("IsActive").Value;
            set => SetOverride(value);
        }
    }

    [SitecoreTemplate(Ids.BannerTemplate)]
    public class Banner : BannerBase, IBanner
    {
        [SitecoreField("Body")]
        public virtual string? Body
        {
            get => TryGetOverride(out string? value) ? value : GetField<TextField>("Body").Value;
            set => SetOverride(value);
        }

        [SitecoreField("Style")]
        public virtual Style? Style
        {
            get => TryGetOverride(out Style? value) ? value : GetField<ItemReferenceField>("Style").AsItem<Style>();
            set => SetOverride(value);
        }

        [SitecoreField("Slides")]
        public virtual IEnumerable<ISlide> Slides
        {
            get => TryGetOverride(out IEnumerable<ISlide>? value) ? value! : GetField<MultilistField>("Slides").As<Slide>();
            set => SetOverride(value);
        }

        [SitecoreField("Image")]
        public virtual Image? Image
        {
            get
            {
                if (!TryGetOverride(out Image? value))
                {
                    SetOverride(value = GlassBridge.Read<Image>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }

        [SitecoreField("Link")]
        public virtual Link? Link
        {
            get
            {
                if (!TryGetOverride(out Link? value))
                {
                    SetOverride(value = GlassBridge.Read<Link>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }
    }

    // No template on the classes below: InferType would find more than one class for the template of the banner.
    public class Dates : ExtendedItem
    {
        [SitecoreField("Date")]
        public virtual DateTime Date
        {
            get => TryGetOverride(out DateTime value) ? value : Sitecore.DateUtil.ToServerTime(GetField<DateField>("Date"));
            set => SetOverride(value);
        }

        [SitecoreField("OptionalDate")]
        public virtual DateTime? OptionalDate
        {
            get => TryGetOverride(out DateTime? value)
                ? value
                : GetField<DateField>("OptionalDate").Value is DateTime date ? Sitecore.DateUtil.ToServerTime(date) : (DateTime?)null;
            set => SetOverride(value);
        }
    }

    /// <summary>Values of Glass Mapper, and classes that are not converted yet.</summary>
    public class GlassValues : ExtendedItem
    {
        [SitecoreField("File")]
        public virtual File? File
        {
            get
            {
                if (!TryGetOverride(out File? value))
                {
                    SetOverride(value = GlassBridge.Read<File>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }

        [SitecoreField("Style")]
        public virtual Guid StyleId
        {
            get
            {
                if (!TryGetOverride(out Guid value))
                {
                    SetOverride(value = GlassBridge.Read<Guid>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }

        [SitecoreField("Style")]
        public virtual Before.Style? Style
        {
            get
            {
                if (!TryGetOverride(out Before.Style? value))
                {
                    SetOverride(value = GlassBridge.Read<Before.Style>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }

        [SitecoreField("Slides")]
        public virtual IEnumerable<Before.Slide>? Slides
        {
            get
            {
                if (!TryGetOverride(out IEnumerable<Before.Slide>? value))
                {
                    SetOverride(value = GlassBridge.Read<IEnumerable<Before.Slide>>(this));
                }

                return value;
            }
            set => SetOverride(value);
        }
    }

    public class SavedText : BannerBase
    {
    }

    public class SavedRichText : ExtendedItem
    {
        [SitecoreField("Body")]
        public virtual string? Body
        {
            get => TryGetOverride(out string? value) ? value : GetField<TextField>("Body").Value;
            set => SetOverride(value);
        }
    }
}
