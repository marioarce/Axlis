using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Axlis.ORM.Bridge.GlassMapper.Steps;
using Axlis.ORM.SitecoreApi;
using Glass.Mapper.Configuration.Attributes;
using Glass.Mapper.Pipelines.ObjectConstruction;
using Glass.Mapper.Pipelines.ObjectConstruction.Tasks.CreateConcrete;
using Glass.Mapper.Sc.IoC;
using Glass.Mapper.Sc.Pipelines.ObjectConstruction;
using Microsoft.Extensions.DependencyInjection;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>Tests for the steps that the bridge adds to Glass Mapper.</summary>
public sealed class StepsTests
{
    private readonly GlassSetup _glass = new();

    /// <summary>A class that was not found at start gets its configuration when it is asked for.</summary>
    [Fact]
    public void Class_ThatWasNotFoundAtStart_IsAdded()
    {
        var configuration = _glass.Find(typeof(GenericPage<int>));

        Assert.IsType<ConvertedClassConfiguration>(configuration);
        Assert.Same(configuration, _glass.Find(typeof(GenericPage<int>)));
    }

    /// <summary>Other classes stay with Glass Mapper.</summary>
    [Fact]
    public void OtherClass_StaysWithGlassMapper()
        => Assert.IsNotType<ConvertedClassConfiguration>(_glass.Find(typeof(NotConverted)));

    /// <summary>Rule 1: the class itself has the template.</summary>
    [Fact]
    public void InferType_TemplateOfTheClass_ReturnsTheClass()
    {
        _glass.Load(typeof(SharedA), typeof(SharedB));

        Assert.Equal(typeof(SharedB), _glass.Find(typeof(SharedB), Templates.Shared, inferType: true)?.Type);
        Assert.Empty(_glass.Log.Warnings);
    }

    /// <summary>Rule 2: one class has the template and fits, for an interface and for a base class.</summary>
    [Theory]
    [InlineData(typeof(IPage))]
    [InlineData(typeof(IArticle))]
    [InlineData(typeof(Page))]
    public void InferType_OneClass_IsUsed(Type requested)
    {
        // The interface has the same template, and is there first.
        _glass.Context.Load(new AttributeTypeLoader(typeof(IArticle)));
        _glass.Load(typeof(Article), typeof(Page));

        Assert.Equal(typeof(Article), _glass.Find(requested, Templates.Article, inferType: true)?.Type);
        Assert.Empty(_glass.Log.Warnings);
    }

    /// <summary>Rule 3: several classes fit. The first by name is used, and there is one warning.</summary>
    [Fact]
    public void InferType_SeveralClasses_UsesTheFirstByName()
    {
        _glass.Load(typeof(SharedB), typeof(SharedA));

        Assert.Equal(typeof(SharedA), _glass.Find(typeof(IPage), Templates.Shared, inferType: true)?.Type);
        Assert.Equal(typeof(SharedA), _glass.Find(typeof(IPage), Templates.Shared, inferType: true)?.Type);
        var warning = Assert.Single(_glass.Log.Warnings);
        Assert.Contains(typeof(SharedA).FullName + ", " + typeof(SharedB).FullName, warning);
    }

    /// <summary>Rule 4: no converted class fits, so Glass Mapper decides.</summary>
    [Fact]
    public void InferType_NoClass_StaysWithGlassMapper()
    {
        _glass.Context.Load(new AttributeTypeLoader(typeof(IOnlyGlass)));
        _glass.Load(typeof(Page), typeof(Article));

        Assert.Equal(typeof(IOnlyGlass), _glass.Find(typeof(IOnlyGlass), Templates.Interface, inferType: true)?.Type);
        Assert.Equal(typeof(Page), _glass.Find(typeof(Page), Templates.Unknown, inferType: true)?.Type);
        Assert.Equal(typeof(Article), _glass.Find(typeof(Article), Templates.Page, inferType: true)?.Type);
    }

    /// <summary>A class that comes later can be the right one for an earlier question.</summary>
    [Fact]
    public void InferType_ClassThatIsAddedLater_IsUsed()
    {
        _glass.Load(typeof(Page));
        Assert.Equal(typeof(Page), _glass.Find(typeof(Page), Templates.Article, inferType: true)?.Type);

        _glass.Find(typeof(Article));

        Assert.Equal(typeof(Article), _glass.Find(typeof(Page), Templates.Article, inferType: true)?.Type);
    }

    /// <summary>Without the setting, the template makes no difference.</summary>
    [Fact]
    public void NoInferType_ReturnsTheRequestedClass()
    {
        _glass.Load(typeof(Page), typeof(Article));

        Assert.Equal(typeof(Page), _glass.Find(typeof(Page), Templates.Article)?.Type);
    }

    /// <summary>The object is created after the checks and the cache of Glass Mapper, and before its own step.</summary>
    [Fact]
    public void Steps_AreAtTheirPlaces()
    {
        var resolver = new DependencyResolver(new Glass.Mapper.Sc.Config());

        AddBridgeSteps.Add(resolver, _glass.Log);

        Assert.IsType<FindConvertedClass>(resolver.ConfigurationResolverFactory.GetItems().First());
        var steps = resolver.ObjectConstructionFactory.GetItems().ToList();
        var own = steps.FindIndex(step => step is CreateConvertedClass);
        Assert.IsType<EnforcedTemplateCheck>(steps[own - 1]);
        Assert.IsType<CreateConcreteTask>(steps[own + 1]);
    }

    /// <summary>A site can have its own class in place of the step of Glass Mapper.</summary>
    [Fact]
    public void Steps_WorkWithADerivedStep()
    {
        var resolver = new DependencyResolver(new Glass.Mapper.Sc.Config());
        resolver.ObjectConstructionFactory.Replace<CreateConcreteTask, OwnCreateConcrete>(() => new OwnCreateConcrete(resolver));

        AddBridgeSteps.Add(resolver, _glass.Log);

        var steps = resolver.ObjectConstructionFactory.GetItems().ToList();
        Assert.IsType<OwnCreateConcrete>(steps[steps.FindIndex(step => step is CreateConvertedClass) + 1]);
    }

    /// <summary>Without the step there is no right place, and the message says so.</summary>
    [Fact]
    public void Steps_WithoutTheStepOfGlassMapper_Throw()
    {
        var resolver = new DependencyResolver(new Glass.Mapper.Sc.Config());
        resolver.ObjectConstructionFactory.Remove<CreateConcreteTask>();

        var exception = Assert.Throws<InvalidOperationException>(() => AddBridgeSteps.Add(resolver, _glass.Log));

        Assert.Contains(nameof(CreateConcreteTask), exception.Message);
    }

    /// <summary>The services are registered once, also if the site did it itself.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Services_AreRegisteredOnce(bool siteDidIt)
    {
        var services = new ServiceCollection();
        if (siteDidIt)
        {
            services.AddAxlisORMSitecoreApi();
        }

        new BridgeConfigurator().Configure(services);

        Assert.Single(services, service => service.ServiceType == typeof(SitecoreApiItemSource));
    }

    /// <summary>A model that was made by hand has no Sitecore item.</summary>
    [Fact]
    public void Unwrap_ModelMadeByHand_IsNull()
    {
        Assert.Null(SitecoreApiItemSource.Unwrap(new Page()));
    }

    private sealed class OwnCreateConcrete(DependencyResolver resolver) : CreateConcreteTask(resolver.LazyLoadingHelper)
    {
    }
}
