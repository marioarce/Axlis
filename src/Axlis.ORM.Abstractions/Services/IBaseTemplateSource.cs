namespace Axlis.ORM.Services;

/// <summary>
/// Optional addition to <see cref="IItemSource"/> for sources that can tell from which templates an item inherits.
/// <c>Axes.GetChildren&lt;T&gt;</c> and similar methods need it to find items whose template inherits from the one of
/// <c>T</c>. A source whose items know their base templates already does not need it.
/// </summary>
public interface IBaseTemplateSource
{
    /// <summary>Gets the base templates of the templates of some items.</summary>
    /// <param name="items">The requests for the items.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// For each request, in the same order, the IDs of all direct and indirect base templates of the item's template.
    /// <c>null</c> for an item that does not exist.
    /// </returns>
    /// <exception cref="NotSupportedException">A request has a part that this source does not support.</exception>
    Task<IReadOnlyList<IReadOnlyCollection<string>?>> GetBaseTemplateIdsAsync(
        IReadOnlyList<ItemRequest> items, CancellationToken ct = default);
}
