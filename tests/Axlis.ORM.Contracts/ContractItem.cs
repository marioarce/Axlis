using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Contracts;

/// <summary>A model that reads any field, so the checks see the same values as the models of a project.</summary>
internal sealed class ContractItem(Item item) : ExtendedItem(item)
{
    public TField Get<TField>(string fieldName) where TField : BaseField => GetField<TField>(fieldName);
}
