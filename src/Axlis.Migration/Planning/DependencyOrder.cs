namespace Axlis.Migration.Planning;

/// <summary>Sorts names so that each one comes after the names it needs.</summary>
internal static class DependencyOrder
{
    /// <summary>
    /// Gives the levels, from the names that need nothing. A level has groups: names that need each other in a circle
    /// form one group, and every other name is a group of its own.
    /// </summary>
    public static List<List<List<string>>> GetLevels(IEnumerable<string> names, Func<string, IEnumerable<string>> getNeeded)
    {
        var sorted = names.Order(StringComparer.Ordinal).ToList();
        var reachable = sorted.ToDictionary(name => name, name => FindReachable(name, getNeeded), StringComparer.Ordinal);

        // Two names are in a circle if each can be reached from the other.
        var groups = sorted
            .Select(name => sorted.Where(other => other == name || (reachable[name].Contains(other) && reachable[other].Contains(name))).ToList())
            .DistinctBy(group => group[0])
            .ToList();

        var levels = new Dictionary<string, int>(StringComparer.Ordinal);

        // A group can reach everything that the groups it needs can reach, and more. So this order puts them first.
        foreach (var group in groups.OrderBy(group => reachable[group[0]].Except(group).Count()))
        {
            var level = group.SelectMany(getNeeded).Except(group).Select(needed => levels[needed] + 1).DefaultIfEmpty(0).Max();
            foreach (var name in group)
            {
                levels[name] = level;
            }
        }

        return groups.GroupBy(group => levels[group[0]]).OrderBy(level => level.Key).Select(level => level.ToList()).ToList();
    }

    private static HashSet<string> FindReachable(string start, Func<string, IEnumerable<string>> getNeeded)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>([start]);
        while (pending.TryPop(out var name))
        {
            foreach (var needed in getNeeded(name).Where(found.Add))
            {
                pending.Push(needed);
            }
        }

        return found;
    }
}
