using System.Reflection;
using System.Web.Compilation;
using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Glass.Mapper.Sc.Pipelines.GetGlassLoaders;

namespace Axlis.ORM.Bridge.GlassMapper;

/// <summary>
/// Gives Glass Mapper a configuration for every converted class of the site. A processor of the pipeline
/// <c>glassMapper.getGlassLoaders</c>.
/// </summary>
public sealed class AddConvertedClasses : GetGlassLoadersProcessor
{
    /// <inheritdoc/>
    public override void Process(GetGlassLoadersPipelineArgs args)
    {
        // Also the assemblies in the bin folder that nothing has used yet.
        var assemblies = BuildManager.GetReferencedAssemblies().Cast<Assembly>();
        var log = new BridgeLog();

        // First, because Glass Mapper keeps the first configuration of a class.
        args.Loaders.Insert(0, new ConvertedClassLoader(args.Context, ConvertedClasses.Find(assemblies, log), log));
    }
}
