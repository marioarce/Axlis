using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Glass.Mapper.Sc.DataMappers;
using Glass.Mapper.Sc.Fields;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>Tests for <see cref="GlassBridge"/>. Values of a real item are checked on a site.</summary>
public sealed class GlassBridgeTests
{
    private readonly GlassSetup _glass = new();

    /// <summary>A model that a unit test makes itself has default values.</summary>
    [Fact]
    public void Read_WithoutAnItem_ReturnsTheDefault()
    {
        var model = new WithGlassValues();

        Assert.Null(model.Image);
        Assert.Equal(Guid.Empty, model.Key);
    }

    /// <summary>An empty value would hide that the model has the wrong source.</summary>
    [Fact]
    public void Read_ItemFromAnotherSource_Throws()
    {
        var model = new WithGlassValues();
        model.SetInnerItem(new Item("id", "/home", "home", null, 1, false, null, null, null, null));

        var exception = Assert.Throws<InvalidOperationException>(() => model.Image);

        Assert.Contains(typeof(WithGlassValues).FullName + ".Image", exception.Message);
    }

    /// <summary>A value that was set does not need Glass Mapper.</summary>
    [Fact]
    public void Value_ThatWasSet_IsReturned()
    {
        var image = new Image();

        Assert.Same(image, new WithGlassValues { Image = image }.Image);
    }

    /// <summary>The converter is the one that Glass Mapper chooses for the type, also for a class that comes late.</summary>
    [Theory]
    [InlineData("Image", typeof(SitecoreFieldImageMapper))]
    [InlineData("Link", typeof(SitecoreFieldLinkMapper))]
    [InlineData("File", typeof(SitecoreFieldFileMapper))]
    [InlineData("Key", typeof(SitecoreFieldGuidMapper))]
    [InlineData("Day", typeof(SitecoreFieldEnumMapper))]
    [InlineData("Old", typeof(SitecoreFieldTypeMapper))]
    [InlineData("OldOnes", typeof(SitecoreFieldIEnumerableMapper))]
    public void Converter_IsTheOneOfGlassMapper(string property, Type expected)
        => Assert.IsType(expected, GlassBridge.GetConverter(_glass.Context, typeof(WithGlassValues), property));

    /// <summary>A property that Glass Mapper does not know is named in the message.</summary>
    [Theory]
    [InlineData("WithoutAttribute")]
    [InlineData("DoesNotExist")]
    public void Property_WithoutConfiguration_Throws(string property)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => GlassBridge.GetConverter(_glass.Context, typeof(WithGlassValues), property));

        Assert.Contains(typeof(WithGlassValues).FullName + "." + property, exception.Message);
    }

    public class WithGlassValues : ExtendedItem
    {
        [SitecoreField("Image")]
        public Image? Image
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
        public Link? Link => GlassBridge.Read<Link>(this);

        [SitecoreField("File")]
        public Glass.Mapper.Sc.Fields.File? File => GlassBridge.Read<Glass.Mapper.Sc.Fields.File>(this);

        [SitecoreField("Key")]
        public Guid Key => GlassBridge.Read<Guid>(this);

        [SitecoreField("Day")]
        public DayOfWeek Day => GlassBridge.Read<DayOfWeek>(this);

        [SitecoreField("Old")]
        public NotConverted? Old => GlassBridge.Read<NotConverted>(this);

        [SitecoreField("Old Ones")]
        public IEnumerable<NotConverted>? OldOnes => GlassBridge.Read<IEnumerable<NotConverted>>(this);

        public Image? WithoutAttribute => GlassBridge.Read<Image>(this);
    }
}
