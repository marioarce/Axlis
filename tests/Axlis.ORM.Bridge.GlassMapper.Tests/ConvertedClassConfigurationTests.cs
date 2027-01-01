using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Axlis.ORM.Core;
using Glass.Mapper;
using Glass.Mapper.Sc.Configuration;
using Glass.Mapper.Configuration.Attributes;
using Glass.Mapper.Sc.DataMappers;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>Tests for the configuration that Glass Mapper gets for a converted class.</summary>
public sealed class ConvertedClassConfigurationTests
{
    private readonly GlassSetup _glass = new();

    /// <summary>The template and the fields come from the attributes. Other properties are left out.</summary>
    [Fact]
    public void Configuration_ComesFromTheAttributes()
    {
        var configuration = GetConfiguration(typeof(Page));

        Assert.Equal(new ID(Templates.Page), configuration.TemplateId);
        Assert.Equal(["IsActive", "Summary", "Title"], GetNames(configuration));
        var title = GetField(configuration, "Title");
        Assert.Equal("Page Title", title.FieldName);
        Assert.Equal(new ID("{AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA}"), title.FieldId);
        Assert.Null(GetField(configuration, "IsActive").FieldId);
        Assert.Empty(_glass.Log.Warnings);
    }

    /// <summary>Only properties that can be set are saved.</summary>
    [Fact]
    public void Property_WithoutSetter_IsReadOnly()
    {
        var configuration = GetConfiguration(typeof(Page));

        Assert.False(GetField(configuration, "Title").ReadOnly);
        Assert.False(configuration["Title"].Mapper.ReadOnly);
        Assert.True(GetField(configuration, "IsActive").ReadOnly);
        Assert.True(configuration["IsActive"].Mapper.ReadOnly);
    }

    /// <summary>Glass Mapper chooses its converters itself, as for any other class.</summary>
    [Fact]
    public void Property_GetsTheConverterOfGlassMapper()
    {
        var configuration = GetConfiguration(typeof(Article));

        Assert.IsType<SitecoreFieldStringMapper>(configuration["Title"].Mapper);
        Assert.IsType<SitecoreFieldBooleanMapper>(configuration["IsActive"].Mapper);
        Assert.IsType<SitecoreFieldTypeMapper>(configuration["ParentPage"].Mapper);
        Assert.IsType<SitecoreFieldIEnumerableMapper>(configuration["Pages"].Mapper);
    }

    /// <summary>Inherited fields are there, also if the class overrides the property without the attribute.</summary>
    [Fact]
    public void Configuration_HasInheritedFields()
    {
        var configuration = GetConfiguration(typeof(Article));

        Assert.Equal(["IsActive", "Pages", "ParentPage", "Summary", "Title"], GetNames(configuration));
        Assert.Equal("Page Title", GetField(configuration, "Title").FieldName);
        Assert.Equal(typeof(Article), configuration["Title"].PropertyInfo.DeclaringType);
    }

    /// <summary>A property that hides another one and has no attribute is no field.</summary>
    [Fact]
    public void Property_ThatHidesAField_IsLeftOut()
        => Assert.Equal(["IsActive", "Title"], GetNames(GetConfiguration(typeof(SharedA))));

    /// <summary>A wrong ID is a warning with its place, and the site still starts.</summary>
    [Fact]
    public void WrongId_IsAWarning()
    {
        var configuration = GetConfiguration(typeof(WrongIds));

        Assert.Null(configuration.TemplateId);
        Assert.Null(GetField(configuration, "Text").FieldId);
        Assert.Collection(
            _glass.Log.Warnings,
            warning => Assert.Contains($"template ID of {typeof(WrongIds).FullName}", warning),
            warning => Assert.Contains($"field ID of {typeof(WrongIds).FullName}.Text", warning));
    }

    /// <summary>
    /// Glass Mapper asks for the address of the item, and does not fail. A model without a Sitecore item has none.
    /// </summary>
    [Fact]
    public void Item_IsFoundByItsAddress()
    {
        var configuration = GetConfiguration(typeof(Page));
        var model = new Page();

        Assert.Equal(ID.Null, configuration.GetId(model));
        Assert.Null(configuration.GetLanguage(model));
        model.SetInnerItem(new Item("id", "/home", "home", null, 1, false, null, null, null, null));
        Assert.Equal(ID.Null, configuration.GetId(model));
        Assert.DoesNotContain(configuration.Properties, property => property is SitecoreInfoConfiguration);
    }

    /// <summary>The lookup behind <c>Editable</c> works for the class, an interface and a nested model.</summary>
    [Fact]
    public void Expression_FindsTheField()
    {
        _glass.Load(typeof(Page), typeof(Article));
        var article = new Article();

        Assert.Equal("Page Title", FindField<Article>(article, model => model.Title!));
        Assert.Equal("Page Title", FindField<IPage>(article, model => model.Title!));
        Assert.Equal("Page Title", FindField<Tuple<Page>>(Tuple.Create(new Page()), model => model.Item1.Title!));
    }

    /// <summary>A configuration from before the conversion is replaced, with a warning.</summary>
    [Fact]
    public void OldConfiguration_IsReplaced()
    {
        _glass.Context.Load(new AttributeTypeLoader(typeof(LeftAttribute)));
        Assert.IsNotType<ConvertedClassConfiguration>(_glass.Context[typeof(LeftAttribute)]);

        _glass.Load(typeof(LeftAttribute));

        Assert.IsType<ConvertedClassConfiguration>(_glass.Context[typeof(LeftAttribute)]);
        Assert.Contains(typeof(LeftAttribute).FullName, Assert.Single(_glass.Log.Warnings));
    }

    /// <summary>
    /// The start file of Glass Mapper puts the loaders of the project before the ones of the pipeline, in one call.
    /// </summary>
    [Fact]
    public void OldConfiguration_FromALoaderInTheSameCall_IsReplaced()
    {
        _glass.Context.Load(
            new AttributeTypeLoader(typeof(LeftAttribute)),
            new ConvertedClassLoader(_glass.Context, [typeof(LeftAttribute)], _glass.Log));

        Assert.IsType<ConvertedClassConfiguration>(_glass.Context[typeof(LeftAttribute)]);
        Assert.Single(_glass.Log.Warnings);
    }

    /// <summary>The first configuration stays when a later loader has one, too.</summary>
    [Fact]
    public void OldConfiguration_FromALaterLoader_IsIgnored()
    {
        _glass.Context.Load(
            new ConvertedClassLoader(_glass.Context, [typeof(LeftAttribute)], _glass.Log),
            new AttributeTypeLoader(typeof(LeftAttribute)));

        Assert.IsType<ConvertedClassConfiguration>(_glass.Context[typeof(LeftAttribute)]);
    }

    private static string FindField<T>(T model, System.Linq.Expressions.Expression<Func<T, object>> expression, GlassSetup glass)
        => ((SitecoreFieldConfiguration)Utilities.GetGlassProperty<T, SitecoreTypeConfiguration>(expression, glass.Context, model)).FieldName;

    private string FindField<T>(T model, System.Linq.Expressions.Expression<Func<T, object>> expression)
        => FindField(model, expression, _glass);

    private static IEnumerable<string> GetNames(SitecoreTypeConfiguration configuration)
        => configuration.Properties.Select(property => property.PropertyInfo.Name).OrderBy(name => name, StringComparer.Ordinal);

    private static SitecoreFieldConfiguration GetField(SitecoreTypeConfiguration configuration, string name)
        => (SitecoreFieldConfiguration)configuration[name];

    private SitecoreTypeConfiguration GetConfiguration(Type type)
        => (SitecoreTypeConfiguration)_glass.Load(type).Context[type];
}
