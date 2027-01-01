using Axlis.ORM.Bridge.GlassMapper.Configuration;
using Axlis.ORM.Core;
using Axlis.ORM.SitecoreApi;
using Glass.Mapper;
using Glass.Mapper.Pipelines.ObjectConstruction;
using Glass.Mapper.Sc;

namespace Axlis.ORM.Bridge.GlassMapper.Steps;

/// <summary>Creates the object of a converted class. Glass Mapper has checked the item before this step.</summary>
internal sealed class CreateConvertedClass : AbstractObjectConstructionTask
{
    private static readonly SitecoreApiItemSource Source = new();

    public CreateConvertedClass() => Name = nameof(CreateConvertedClass);

    public override void Execute(ObjectConstructionArgs args)
    {
        if (args.Result == null
            && args.Configuration is ConvertedClassConfiguration { Type: var type }
            && args.AbstractTypeCreationContext is SitecoreTypeCreationContext { Item: { } item })
        {
            if (args.Options.ConstructorParameters?.Any() == true || !ConvertedClasses.HasConstructor(type))
            {
                throw new MapperException(
                    $"{type.FullName} is an Axlis class. It needs a constructor without parameters, and it cannot get any.");
            }

            var model = (ExtendedItem)Activator.CreateInstance(type);
            model.SetInnerItem(Source.Wrap(item)!);
            args.Result = model;
        }

        base.Execute(args);
    }
}
