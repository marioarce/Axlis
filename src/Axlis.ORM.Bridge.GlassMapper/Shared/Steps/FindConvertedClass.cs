using System.Collections.Concurrent;
using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Glass.Mapper;
using Glass.Mapper.Pipelines.ConfigurationResolver;
using Glass.Mapper.Sc;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Steps;

/// <summary>
/// Finds the configuration of a converted class, also of one that was not found at start. When <c>InferType</c> is
/// on, it chooses the converted class for the template of the item.
/// </summary>
/// <remarks>
/// With <c>InferType</c>, Glass Mapper takes any class or interface with the template. If a class and its interface
/// both have one, the result depends on their order in memory.
/// </remarks>
internal sealed class FindConvertedClass : AbstractConfigurationResolverTask
{
    private static readonly ConcurrentDictionary<(Context, Type, ID), ConvertedClassConfiguration?> Choices = new();

    private readonly BridgeLog _log;

    public FindConvertedClass(BridgeLog log)
    {
        Name = nameof(FindConvertedClass);
        _log = log;
    }

    public override void Execute(ConfigurationResolverArgs args)
    {
        if (args.Result == null)
        {
            args.Result = Find(args);
        }

        base.Execute(args);
    }

    /// <summary>Returns the configuration to use, or <c>null</c> to leave it to Glass Mapper.</summary>
    private ConvertedClassConfiguration? Find(ConfigurationResolverArgs args)
    {
        var requested = args.Options.Type;
        ConvertedClassConfiguration? own = null;
        if (ConvertedClasses.IsConverted(requested))
        {
            own = args.Context[requested] as ConvertedClassConfiguration;
            if (own == null)
            {
                own = ConvertedClassLoader.Add(args.Context, requested, _log);

                // The new class can be the right one for an interface or a base class, too.
                Choices.Clear();
            }
        }

        if (!args.Options.InferType
            || args.AbstractTypeCreationContext is not SitecoreTypeCreationContext creation
            || (creation.Item?.TemplateID ?? creation.TemplateId) is not { } template
            || own?.TemplateId == template)
        {
            return own;
        }

        return Choices.GetOrAdd((args.Context, requested, template), _ => Choose(args.Context, requested, template)) ?? own;
    }

    private ConvertedClassConfiguration? Choose(Context context, Type requested, ID template)
    {
        var fitting = context.TypeConfigurations.Values
            .OfType<ConvertedClassConfiguration>()
            .Where(configuration => configuration.TemplateId == template && requested.IsAssignableFrom(configuration.Type))
            .OrderBy(configuration => configuration.Type.FullName, StringComparer.Ordinal)
            .ToList();
        if (fitting.Count > 1)
        {
            _log.Warn($"Several classes have the template {template} and fit {requested.FullName}: "
                + string.Join(", ", fitting.Select(configuration => configuration.Type.FullName))
                + ". The bridge uses the first one.");
        }

        return fitting.FirstOrDefault();
    }
}
