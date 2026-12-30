using System.Collections.Concurrent;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core;

/// <summary>
/// The field objects of one model that were made from one field collection. When the item gets another
/// collection, the model drops them all together. Safe to use from several threads.
/// </summary>
internal sealed class FieldObjects
{
    private readonly ConcurrentDictionary<Type, ConcurrentDictionary<string, BaseField>> _byType = new();

    public FieldObjects(IReadOnlyCollection<IItemTemplateField>? source)
    {
        Source = source;
    }

    /// <summary>The collection that the field objects were made from.</summary>
    public IReadOnlyCollection<IItemTemplateField>? Source { get; }

    public TField Get<TField>(string fieldName) where TField : BaseField
        => (TField)_byType
            .GetOrAdd(typeof(TField), _ => new ConcurrentDictionary<string, BaseField>(StringComparer.OrdinalIgnoreCase))
            .GetOrAdd(fieldName, Create<TField>);

    private BaseField Create<TField>(string fieldName) where TField : BaseField
    {
        var rawField = Source?
            .OfType<ItemTemplateField>()
            .FirstOrDefault(f => string.Equals(f.FieldName, fieldName, StringComparison.OrdinalIgnoreCase))
            ?? ItemTemplateField.Empty(fieldName);

        return (TField)Activator.CreateInstance(typeof(TField), rawField)!;
    }
}
