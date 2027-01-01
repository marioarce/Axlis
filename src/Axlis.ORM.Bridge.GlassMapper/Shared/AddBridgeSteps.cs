using Axlis.ORM.Bridge.GlassMapper.Steps;
using Glass.Mapper.Pipelines.ObjectConstruction.Tasks.CreateConcrete;
using Glass.Mapper.Sc.IoC;
using Glass.Mapper.Sc.Pipelines.CreateResolver;

namespace Axlis.ORM.Bridge.GlassMapper;

/// <summary>
/// Adds the steps for converted classes to Glass Mapper. A processor of the pipeline
/// <c>glassMapper.createResolver</c>.
/// </summary>
public sealed class AddBridgeSteps : CreateResolverProcessor
{
    /// <inheritdoc/>
    public override void Process(CreateResolverPipelineArgs args) => Add(args.DependencyResolver, new BridgeLog());

    internal static void Add(IDependencyResolver resolver, BridgeLog log)
    {
        resolver.ConfigurationResolverFactory.First(() => new FindConvertedClass(log));

        // After the checks and the cache. By position, because a site can have its own class instead of this step.
        var position = resolver.ObjectConstructionFactory.GetItems().ToList().FindIndex(step => step is CreateConcreteTask);
        if (position < 0)
        {
            throw new InvalidOperationException(
                $"The bridge needs the step {nameof(CreateConcreteTask)} of Glass Mapper, or a class that derives from it. "
                + "This site has removed or replaced it.");
        }

        resolver.ObjectConstructionFactory.Insert(position, () => new CreateConvertedClass());
    }
}
