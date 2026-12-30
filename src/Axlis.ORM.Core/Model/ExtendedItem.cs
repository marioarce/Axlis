using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core;

/// <summary>
/// Base class for all strongly-typed Sitecore template POCOs.
/// Extends <see cref="BaseItem"/> with <see cref="Axes"/> tree traversal,
/// <see cref="GetCacheKeyValue"/> cache-key support, and a
/// <see cref="GetField{TField}(string)"/> helper for declarative field accessors.
/// <para>
/// Decorate subclasses with <c>[SitecoreTemplate]</c> and properties with
/// <c>[SitecoreField]</c> for codegen-readiness.
/// </para>
/// </summary>
public class ExtendedItem : BaseItem, IExtendedItem
{
    // Ambient lazy-loader injected by the Axlis (facade) package on startup.
    private static IItemLazyLoader? _lazyLoader;

    private FieldObjects? _fieldObjects;
    private ConcurrentDictionary<string, object?>? _overrides;

    /// <summary>Initializes the ambient lazy-loader used by <see cref="ExtendedItem.RawInnerItem"/> and <see cref="AxesAdapter"/>.</summary>
    /// <remarks>Call this once at application startup — the <c>Axlis.ORM</c> package's
    /// <c>UseAxlis(IServiceProvider)</c> extension method calls this for you; you should not
    /// need to call it directly unless you are wiring a custom host without that extension.</remarks>
    public static void Initialize(IItemLazyLoader loader) => _lazyLoader = loader;

    /// <summary>Clears the ambient lazy-loader (for testing).</summary>
    public static void Reset() => _lazyLoader = null;

    /// <summary>Initializes an empty instance (inner item set later).</summary>
    public ExtendedItem() { }

    /// <summary>Initializes with an already-loaded <see cref="Item"/>.</summary>
    public ExtendedItem(Item item) : base(item) { }

    /// <summary>
    /// Gets the underlying raw <see cref="Item"/>, lazy-fetching via <see cref="IItemLazyLoader"/>
    /// if the item was not fully loaded at construction time.
    /// </summary>
    public new Item? RawInnerItem
    {
        get
        {
            var inner = base.RawInnerItem;
            if (inner == null && _lazyLoader != null && Id != null)
            {
                inner = _lazyLoader.LoadItem(Id);
                if (inner != null) SetInnerItem(inner);
            }
            return inner;
        }
    }

    /// <inheritdoc/>
    public IAxes Axes => new AxesAdapter(RawInnerItem!, _lazyLoader);

    /// <inheritdoc/>
    public string GetCacheKeyValue()
    {
        var sb = new StringBuilder(InitialStringBuilderCapacity);
        sb.Append(GetType().Name);
        sb.Append('|');
        var normalizedId = ItemTemplate.NormalizeGuid(Id);
        sb.Append(string.IsNullOrEmpty(normalizedId) ? "null" : normalizedId);
        sb.Append('|');
        sb.Append(Name?.ToLowerInvariant() ?? "null");
        sb.Append('|');
        sb.Append('v');
        sb.Append(RawInnerItem?.Version.ToString() ?? "null");
        return sb.ToString();
    }

    private const int InitialStringBuilderCapacity = 64;

    /// <summary>
    /// Returns a strongly-typed field wrapper of type <typeparamref name="TField"/> for the given field name.
    /// Returns an empty/sentinel field when the item has no field by that name.
    /// </summary>
    /// <remarks>
    /// Repeated calls return the same object, until the item gets other fields, for example when it is loaded.
    /// </remarks>
    /// <typeparam name="TField">A <see cref="BaseField"/> subtype (e.g. <see cref="TextField"/>).</typeparam>
    /// <param name="fieldName">The Sitecore field name (case-insensitive).</param>
    protected TField GetField<TField>(string fieldName) where TField : BaseField
    {
        var fields = RawInnerItem?.Fields;
        while (true)
        {
            var current = Volatile.Read(ref _fieldObjects);
            if (current != null && ReferenceEquals(current.Source, fields))
            {
                return current.Get<TField>(fieldName);
            }

            // Only one of several threads replaces the objects. The others use its result.
            Interlocked.CompareExchange(ref _fieldObjects, new FieldObjects(fields), current);
        }
    }

    /// <summary>
    /// Sets a value for a property of this object, in memory. <see cref="TryGetOverride{T}"/> returns it from then
    /// on. The item and other objects of the same item do not change, and nothing is written to Sitecore.
    /// </summary>
    /// <example>
    /// <code>
    /// public string? Title
    /// {
    ///     get => TryGetOverride(out string? value) ? value : GetField&lt;TextField&gt;("Title");
    ///     set => SetOverride(value);
    /// }
    /// </code>
    /// </example>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="value">The value. <c>null</c> is a value too.</param>
    /// <param name="propertyName">The property. The compiler fills it in when this is called from the property.</param>
    protected void SetOverride<T>(T value, [CallerMemberName] string propertyName = "")
    {
        var overrides = Volatile.Read(ref _overrides);
        if (overrides == null)
        {
            var created = new ConcurrentDictionary<string, object?>(StringComparer.Ordinal);
            overrides = Interlocked.CompareExchange(ref _overrides, created, null) ?? created;
        }

        overrides[propertyName] = value;
    }

    /// <summary>Gets the value that <see cref="SetOverride{T}"/> set for a property of this object.</summary>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="value">The value, when there is one.</param>
    /// <param name="propertyName">The property. The compiler fills it in when this is called from the property.</param>
    /// <returns><c>true</c> when a value was set, even if it is <c>null</c>.</returns>
    protected bool TryGetOverride<T>(out T? value, [CallerMemberName] string propertyName = "")
    {
        object? stored = null;
        var found = Volatile.Read(ref _overrides)?.TryGetValue(propertyName, out stored) == true;
        value = stored == null ? default : (T)stored;
        return found;
    }
}
