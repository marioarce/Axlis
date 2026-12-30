using System.Collections.Concurrent;

namespace Axlis.ORM.Core.FieldTypes;

/// <summary>
/// The model objects that a field made for its referenced items, one entry for each model class. Repeated reads
/// return the same objects, so a value that was set on one of them stays. Safe to use from several threads.
/// </summary>
internal sealed class ReferencedModels
{
    private readonly ConcurrentDictionary<Type, object> _byClass = new();

    /// <summary>Gets what was kept for <typeparamref name="T"/>, or makes and keeps it.</summary>
    /// <remarks>Several threads may each make a result. All of them get the one that is kept.</remarks>
    public TResult GetOrAdd<T, TResult>(Func<TResult> make) where TResult : class
        => (TResult)_byClass.GetOrAdd(typeof(T), _ => make());

    /// <summary>Makes a model object for an item.</summary>
    public static T Create<T>(Item item) where T : class, IBaseItem
    {
        var model = (T)Activator.CreateInstance(typeof(T))!;
        model.SetInnerItem(item);
        return model;
    }
}
