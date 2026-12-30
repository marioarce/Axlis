using System.Collections.Concurrent;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core;

/// <summary>
/// The field objects of one model that were made from one item. When the model gets another item, or the item
/// other fields, the model drops them all together. Safe to use from several threads.
/// </summary>
internal sealed class FieldObjects
{
    private readonly ConcurrentDictionary<Type, ConcurrentDictionary<string, BaseField>> _byType = new();

    private readonly Item? _item;
    private readonly IReadOnlyCollection<IItemTemplateField>? _fields;

    public FieldObjects(Item? item)
    {
        _item = item;
        _fields = item?.AssignedFields;
    }

    /// <summary>Returns whether the field objects still belong to an item and its current fields.</summary>
    public bool IsFor(Item? item) => ReferenceEquals(_item, item) && ReferenceEquals(_fields, item?.AssignedFields);

    public TField Get<TField>(string fieldName) where TField : BaseField
        => (TField)_byType
            .GetOrAdd(typeof(TField), _ => new ConcurrentDictionary<string, BaseField>(StringComparer.OrdinalIgnoreCase))
            .GetOrAdd(fieldName, Create<TField>);

    private BaseField Create<TField>(string fieldName) where TField : BaseField
    {
        var rawField = _item?.FindField(fieldName) as ItemTemplateField ?? ItemTemplateField.Empty(fieldName);

        return (TField)Activator.CreateInstance(typeof(TField), rawField)!;
    }
}
