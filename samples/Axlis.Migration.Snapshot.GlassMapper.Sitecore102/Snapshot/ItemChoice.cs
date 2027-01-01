namespace Axlis.Migration.Snapshot;

/// <summary>Chooses the items to load. Empty fields are where differences hide.</summary>
public static class ItemChoice
{
    /// <summary>
    /// Half of the number from the items with the most filled fields and the rest from those with the fewest, in the
    /// order of their IDs.
    /// </summary>
    public static IReadOnlyList<Guid> Choose(IEnumerable<(Guid Id, int Filled)> items, int count)
    {
        var all = items.OrderBy(item => item.Id.ToString("D"), StringComparer.Ordinal).ToList();
        if (all.Count <= count)
        {
            return all.Select(item => item.Id).ToList();
        }

        // The sort is stable, so the order of the IDs decides between equal items.
        var most = all.OrderByDescending(item => item.Filled).Take(count / 2).ToList();
        var fewest = all.Except(most).OrderBy(item => item.Filled).Take(count - most.Count);
        return most.Concat(fewest)
            .Select(item => item.Id)
            .OrderBy(id => id.ToString("D"), StringComparer.Ordinal)
            .ToList();
    }
}
