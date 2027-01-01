using System.Globalization;
using System.Reflection;
using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi;
using Sitecore.Data;

namespace Axlis.ORM.Bridge.GlassMapper.Configuration;

/// <summary>A property that no class has. It returns the address of the Sitecore item behind a model.</summary>
/// <remarks>
/// Glass Mapper finds the item of a model through a property with its ID, as <see cref="Guid"/> or <see cref="ID"/>,
/// or with its <see cref="ItemUri"/>. The ID of an Axlis class is text, so this takes the place of the second one.
/// </remarks>
internal sealed class ItemUriProperty : PropertyInfo
{
    /// <summary>The property, for all classes.</summary>
    public static readonly ItemUriProperty Instance = new();

    private ItemUriProperty()
    {
    }

    public override string Name => nameof(ItemUri);

    public override Type PropertyType => typeof(ItemUri);

    public override Type DeclaringType => typeof(ExtendedItem);

    public override Type ReflectedType => typeof(ExtendedItem);

    public override PropertyAttributes Attributes => PropertyAttributes.None;

    public override bool CanRead => true;

    public override bool CanWrite => false;

    public override object? GetValue(object obj, BindingFlags invokeAttr, Binder binder, object[] index, CultureInfo culture)
        => SitecoreApiItemSource.Unwrap((obj as IBaseItem)?.InnerItem)?.Uri;

    public override void SetValue(object obj, object value, BindingFlags invokeAttr, Binder binder, object[] index, CultureInfo culture)
        => throw new NotSupportedException();

    public override MethodInfo[] GetAccessors(bool nonPublic) => [];

    public override MethodInfo? GetGetMethod(bool nonPublic) => null;

    public override MethodInfo? GetSetMethod(bool nonPublic) => null;

    public override ParameterInfo[] GetIndexParameters() => [];

    public override object[] GetCustomAttributes(bool inherit) => [];

    public override object[] GetCustomAttributes(Type attributeType, bool inherit) => [];

    public override bool IsDefined(Type attributeType, bool inherit) => false;
}
