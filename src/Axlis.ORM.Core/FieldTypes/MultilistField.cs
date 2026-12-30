using Axlis.ORM.Fields;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// Wraps a Sitecore Multilist or Treelist field that references multiple items.
/// </summary>
public class MultilistField : BaseField, IMultilistField
{
    private readonly ReferencedModels _models = new();

    /// <param name="innerField">The raw field data.</param>
    public MultilistField(ItemTemplateField innerField) : base(innerField) { }

    /// <inheritdoc/>
    public override bool IsEmpty => (InnerField.TargetIds?.Count ?? 0) == 0
        && (InnerField.TargetItems?.Count ?? 0) == 0;

    /// <inheritdoc/>
    public IReadOnlyList<string> Ids
    {
        get
        {
            if (InnerField.TargetIds == null)
            {
                return Array.Empty<string>();
            }
            var result = new List<string>();
            foreach (var id in InnerField.TargetIds)
            {
                if (id != null) result.Add(id);
            }
            return result.AsReadOnly();
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> As<T>() where T : class, IBaseItem
    {
        var items = InnerField.TargetItems;
        if (items == null || items.Count == 0)
        {
            return Array.Empty<T>();
        }

        return _models.GetOrAdd<T, IReadOnlyList<T>>(
            () => items.Select(ReferencedModels.Create<T>).ToList().AsReadOnly());
    }
}
