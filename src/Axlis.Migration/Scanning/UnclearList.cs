using Microsoft.CodeAnalysis;

namespace Axlis.Migration.Scanning;

/// <summary>Collects unclear code. The same reason is listed once for each file, at its first place.</summary>
internal sealed class UnclearList
{
    private readonly Dictionary<(string File, string Reason), (CodeLocation Location, string? Model)> _found = [];

    /// <param name="location">The place.</param>
    /// <param name="reason">What is not clear.</param>
    /// <param name="model">The class of the project that may be a model, if the entry is about one.</param>
    public void Add(Location location, string reason, INamedTypeSymbol? model = null)
    {
        var place = CodeScanner.ToCodeLocation(location);
        var key = (place.File, reason);
        if (!_found.TryGetValue(key, out var first) || place.Line < first.Location.Line)
        {
            _found[key] = (place, model?.ToDisplayString());
        }
    }

    public List<UnclearCode> ToList() => _found
        .Select(entry => new UnclearCode(entry.Value.Location, entry.Key.Reason, entry.Value.Model))
        .OrderBy(entry => entry.Location.File, StringComparer.Ordinal)
        .ThenBy(entry => entry.Location.Line)
        .ThenBy(entry => entry.Reason, StringComparer.Ordinal)
        .ToList();
}
