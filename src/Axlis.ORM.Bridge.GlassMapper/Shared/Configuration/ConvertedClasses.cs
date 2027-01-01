using System.Reflection;
using Axlis.ORM.Attributes;
using Axlis.ORM.Core;

namespace Axlis.ORM.Bridge.GlassMapper.Configuration;

/// <summary>Knows which classes are converted: those that derive from <see cref="ExtendedItem"/>.</summary>
internal static class ConvertedClasses
{
    // An empty class whose base class is in another assembly may need only the one with the attributes.
    private static readonly HashSet<string?> AxlisAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        typeof(ExtendedItem).Assembly.GetName().Name,
        typeof(SitecoreTemplateAttribute).Assembly.GetName().Name,
    };

    /// <summary>Returns whether the bridge creates the objects of a class.</summary>
    public static bool IsConverted(Type type)
        => typeof(ExtendedItem).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters;

    /// <summary>Returns whether an object of a class can be made.</summary>
    public static bool HasConstructor(Type type) => type.GetConstructor(Type.EmptyTypes) != null;

    /// <summary>Finds the converted classes of assemblies, ordered by name.</summary>
    public static IReadOnlyList<Type> Find(IEnumerable<Assembly> assemblies, BridgeLog log)
        => assemblies
            .Where(assembly => !assembly.IsDynamic
                && !AxlisAssemblies.Contains(assembly.GetName().Name)
                && assembly.GetReferencedAssemblies().Any(reference => AxlisAssemblies.Contains(reference.Name)))
            .Distinct()
            .SelectMany(assembly => GetTypes(assembly, log))
            .Where(type => IsConverted(type) && HasConstructor(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<Type> GetTypes(Assembly assembly, BridgeLog log)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            log.Warn($"Some types of {assembly.GetName().Name} cannot be read, so a converted class can be missing. "
                + ex.LoaderExceptions.FirstOrDefault()?.Message);
            return ex.Types.Where(type => type != null);
        }
    }
}
