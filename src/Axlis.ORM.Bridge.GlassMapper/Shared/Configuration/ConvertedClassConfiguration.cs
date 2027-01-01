using System.Reflection;
using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Glass.Mapper.Sc.Configuration;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Configuration;

/// <summary>The configuration of a converted class for Glass Mapper, made from the attributes of Axlis.</summary>
/// <remarks>
/// Glass Mapper uses it for <c>Editable</c>, edit frames, <c>InferType</c> and saving. It does not fill the class
/// with it, because the bridge creates the objects.
/// </remarks>
internal sealed class ConvertedClassConfiguration : SitecoreTypeConfiguration
{
    private ConvertedClassConfiguration()
    {
    }

    /// <summary>Makes the configuration of a class.</summary>
    public static ConvertedClassConfiguration Create(Type type, BridgeLog log)
    {
        var configuration = new ConvertedClassConfiguration
        {
            Type = type,
            TemplateId = GetTemplateId(type, log),
            AutoMap = false,
        };

        foreach (var (property, attribute) in GetProperties(type))
        {
            configuration.AddProperty(new SitecoreFieldConfiguration
            {
                PropertyInfo = property,
                FieldName = attribute.FieldName,
                FieldId = ParseId(attribute.FieldId, $"field ID of {type.FullName}.{property.Name}", log),
                ReadOnly = property.GetSetMethod() == null,
            });
        }

        // Not with AddProperty: Glass Mapper would try to fill and save it.
        configuration.ItemUriConfig = new SitecoreInfoConfiguration
        {
            PropertyInfo = ItemUriProperty.Instance,
            Type = SitecoreInfoType.ItemUri,
        };
        return configuration;
    }

    private static ID? GetTemplateId(Type type, BridgeLog log)
        => ParseId(type.GetCustomAttribute<SitecoreTemplateAttribute>()?.TemplateId, $"template ID of {type.FullName}", log);

    private static ID? ParseId(string? value, string name, BridgeLog log)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (Guid.TryParse(value, out var id))
        {
            return new ID(id);
        }

        log.Warn($"The {name} is not an ID: {value}");
        return null;
    }

    private static IEnumerable<(PropertyInfo Property, SitecoreFieldAttribute Attribute)> GetProperties(Type type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var declaring = type; declaring != null && declaring != typeof(ExtendedItem); declaring = declaring.BaseType)
        {
            foreach (var property in declaring.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                // A property in a derived class hides the one in its base class.
                if (property.GetGetMethod() != null
                    && property.GetIndexParameters().Length == 0
                    && names.Add(property.Name)
                    && GetAttribute(property) is { } attribute)
                {
                    yield return (property, attribute);
                }
            }
        }
    }

    /// <summary>Returns the attribute of a property, or the one of the property that it overrides.</summary>
    private static SitecoreFieldAttribute? GetAttribute(PropertyInfo property)
    {
        for (var current = property; current != null; current = GetOverridden(current))
        {
            if (current.GetCustomAttribute<SitecoreFieldAttribute>(inherit: false) is { } attribute)
            {
                return attribute;
            }
        }

        return null;
    }

    private static PropertyInfo? GetOverridden(PropertyInfo property)
    {
        var getter = property.GetGetMethod();
        var root = getter.GetBaseDefinition();
        if (root == getter)
        {
            return null;
        }

        for (var type = property.DeclaringType?.BaseType; type != null; type = type.BaseType)
        {
            var candidate = type.GetProperty(property.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (candidate?.GetGetMethod()?.GetBaseDefinition() == root)
            {
                return candidate;
            }
        }

        return null;
    }
}
