using Microsoft.CodeAnalysis;

namespace Axlis.Migration.Scanning;

/// <summary>Collects unclear code. The same reason is listed once for each file, at its first place.</summary>
internal sealed class UnclearList
{
    private readonly Dictionary<(string File, string Reason), CodeLocation> _found = [];

    public void Add(Location location, string reason)
    {
        var place = CodeScanner.ToCodeLocation(location);
        var key = (place.File, reason);
        if (!_found.TryGetValue(key, out var first) || place.Line < first.Line)
        {
            _found[key] = place;
        }
    }

    public List<UnclearCode> ToList() => _found
        .Select(entry => new UnclearCode(entry.Value, entry.Key.Reason))
        .OrderBy(entry => entry.Location.File, StringComparer.Ordinal)
        .ThenBy(entry => entry.Location.Line)
        .ThenBy(entry => entry.Reason, StringComparer.Ordinal)
        .ToList();
}
