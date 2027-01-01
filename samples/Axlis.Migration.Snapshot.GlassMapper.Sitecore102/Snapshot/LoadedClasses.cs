namespace Axlis.Migration.Snapshot;

/// <summary>
/// Which classes a run loaded. Two equal files prove something about a conversion only if the second run loaded the
/// converted classes, and the files do not have class names.
/// </summary>
public sealed class LoadedClasses
{
    private readonly List<(string Model, Type Type)> _classes = new();
    private string _from = string.Empty;
    private string _to = string.Empty;
    private int _replaced;
    private int _names;

    /// <summary>The class names to look for, with a part of the model names replaced.</summary>
    /// <exception cref="InvalidOperationException">The part to replace is in no model name.</exception>
    public IReadOnlyList<string> Replace(IReadOnlyList<string> models, string from, string to)
    {
        _from = from;
        _to = to;
        _names = models.Count;
        _replaced = from.Length == 0 ? 0 : models.Count(model => model.Contains(from));
        if (from.Length > 0 && _replaced == 0)
        {
            throw new InvalidOperationException($"The text to replace, \"{from}\", is in no model name.");
        }

        return from.Length == 0 ? models : models.Select(model => model.Replace(from, to)).ToList();
    }

    public void Add(string model, Type type) => _classes.Add((model, type));

    /// <summary>What the page says about the run.</summary>
    /// <param name="hasEarlier">Whether this is a run with an earlier snapshot.</param>
    public IReadOnlyList<string> Describe(bool hasEarlier)
    {
        var lines = new List<string>();
        if (_from.Length > 0)
        {
            lines.Add($"Replaced \"{_from}\" with \"{_to}\" in {_replaced} of {_names} model names.");
        }

        var axlis = _classes.Count(entry => ValueReader.IsAxlis(entry.Type));
        lines.Add($"Axlis classes: {axlis} of {_classes.Count} loaded classes.");
        if (hasEarlier && axlis == 0)
        {
            lines.Add("No converted class was tested.");
        }

        lines.AddRange(_classes.Select(entry => $"{entry.Model}: loaded {entry.Type.FullName} from {entry.Type.Assembly.GetName().Name}"));
        return lines;
    }
}
