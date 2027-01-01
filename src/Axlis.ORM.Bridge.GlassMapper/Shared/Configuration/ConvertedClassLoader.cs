using Glass.Mapper;
using Glass.Mapper.Configuration;

namespace Axlis.ORM.Bridge.GlassMapper.Configuration;

/// <summary>Gives the configurations of converted classes to Glass Mapper.</summary>
internal sealed class ConvertedClassLoader(Context context, IReadOnlyList<Type> types, BridgeLog log) : IConfigurationLoader
{
    /// <summary>Adds the configuration of one converted class to Glass Mapper, and returns it.</summary>
    public static ConvertedClassConfiguration? Add(Context context, Type type, BridgeLog log)
    {
        context.Load(new ConvertedClassLoader(context, [type], log));
        return context[type] as ConvertedClassConfiguration;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs step by step while Glass Mapper adds the configurations. So it also sees those that came from another
    /// loader in the same call.
    /// </remarks>
    public IEnumerable<AbstractTypeConfiguration> Load()
    {
        foreach (var type in types)
        {
            if (context.TypeConfigurations.TryGetValue(type, out var old))
            {
                if (old is ConvertedClassConfiguration)
                {
                    continue;
                }

                // Glass Mapper would fill the class with it, and it keeps the first configuration of a class.
                context.TypeConfigurations.TryRemove(type, out _);
                log.Warn($"{type.FullName} is an Axlis class, but it still has a Glass Mapper configuration. The bridge "
                    + "ignores it. Remove its SitecoreGlassMap or its Glass Mapper attributes.");
            }

            yield return ConvertedClassConfiguration.Create(type, log);
        }
    }
}
