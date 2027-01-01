using System.Runtime.CompilerServices;
using Axlis.ORM.Bridge.GlassMapper.Steps;
using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi;
using Glass.Mapper;
using Glass.Mapper.Sc;

namespace Axlis.ORM.Bridge.GlassMapper;

/// <summary>Reads values that only Glass Mapper can make, for properties of Axlis classes.</summary>
public static class GlassBridge
{
    /// <summary>
    /// Returns the value of a property as Glass Mapper makes it, for example its <c>Image</c> or <c>Link</c>, or a
    /// class that is not converted yet.
    /// </summary>
    /// <remarks>
    /// Every call makes a new value. Keep it with <c>SetOverride</c>, so that a change in the value is not lost.
    /// </remarks>
    /// <example>
    /// <code>
    /// [SitecoreField("Image")]
    /// public virtual Image Image
    /// {
    ///     get
    ///     {
    ///         if (!TryGetOverride(out Image value))
    ///         {
    ///             SetOverride(value = GlassBridge.Read&lt;Image&gt;(this));
    ///         }
    ///
    ///         return value;
    ///     }
    ///     set => SetOverride(value);
    /// }
    /// </code>
    /// </example>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="model">The object with the property.</param>
    /// <param name="property">The property. The compiler fills it in when this is called from the property.</param>
    /// <returns>The value. It is the default of the type if the field is empty or the model has no item.</returns>
    /// <exception cref="InvalidOperationException">
    /// The item does not come from the Sitecore API, Glass Mapper has not started, or the property has no
    /// <c>[SitecoreField]</c>.
    /// </exception>
    public static T? Read<T>(ExtendedItem model, [CallerMemberName] string property = "")
    {
        var innerItem = ((IBaseItem)(model ?? throw new ArgumentNullException(nameof(model)))).InnerItem;
        if (innerItem == null)
        {
            return default;
        }

        var name = $"{model.GetType().FullName}.{property}";
        var item = SitecoreApiItemSource.Unwrap(innerItem) ?? throw new InvalidOperationException(
            $"{name} has a value that Glass Mapper makes, so it needs an item from the Sitecore API. This one has another source.");
        var context = Context.Default ?? throw new InvalidOperationException(
            $"{name} has a value that Glass Mapper makes, but Glass Mapper has not started.");

        var converter = GetConverter(context, model.GetType(), property);

        // Not disposed: Glass Mapper loads the classes in the value later, and uses the service for it.
        var service = new SitecoreService(item.Database, context);
        var options = new GetItemByItemOptions(item) { Type = model.GetType() };
        return converter.MapToProperty(new SitecoreDataMappingContext(model, item, service, options)) is { } value ? (T)value : default;
    }

    /// <summary>Returns the converter that Glass Mapper chose for a property.</summary>
    internal static AbstractDataMapper GetConverter(Context context, Type type, string property)
        => FindConvertedClass.GetOrAdd(context, type, new BridgeLog())?[property]?.Mapper ?? throw new InvalidOperationException(
            $"Glass Mapper does not know {type.FullName}.{property}. It must be a public property with the Axlis [SitecoreField].");
}
