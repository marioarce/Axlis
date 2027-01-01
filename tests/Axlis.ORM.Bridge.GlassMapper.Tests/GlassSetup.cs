using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Glass.Mapper;
using Glass.Mapper.Pipelines.ConfigurationResolver;
using Glass.Mapper.Sc;
using Glass.Mapper.Sc.Configuration;
using Glass.Mapper.Sc.IoC;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>A log that keeps its warnings.</summary>
internal sealed class TestLog : BridgeLog
{
    public List<string> Warnings { get; } = [];

    public override void Warn(string message) => Warnings.Add(message);
}

/// <summary>Glass Mapper with the bridge, set up as in a site.</summary>
internal sealed class GlassSetup
{
    private static readonly object ContextLock = new();

    private readonly DependencyResolver _resolver = new(new Glass.Mapper.Sc.Config());

    public GlassSetup()
    {
        AddBridgeSteps.Add(_resolver, Log);

        // Glass Mapper keeps all contexts in one list, which is not safe for tests that run at the same time.
        lock (ContextLock)
        {
            Context = Context.Create(_resolver, Guid.NewGuid().ToString());
        }
    }

    public TestLog Log { get; } = new();

    public Context Context { get; }

    public GlassSetup Load(params Type[] types)
    {
        Context.Load(new ConvertedClassLoader(Context, types, Log));
        return this;
    }

    /// <summary>Runs the steps of Glass Mapper that find the configuration of a class.</summary>
    public SitecoreTypeConfiguration? Find(Type type, string? template = null, bool inferType = false)
    {
        var creation = new SitecoreTypeCreationContext
        {
            Options = new GetItemByIdOptions { Type = type, InferType = inferType },
            TemplateId = template == null ? null : new ID(template),
        };
        var args = new ConfigurationResolverArgs(Context, creation, null);
        new ConfigurationResolver(_resolver.ConfigurationResolverFactory.GetItems()).Run(args);
        return (SitecoreTypeConfiguration?)args.Result;
    }
}
