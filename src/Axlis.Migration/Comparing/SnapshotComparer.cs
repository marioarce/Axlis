using System.Globalization;
using System.Text;

namespace Axlis.Migration.Comparing;

/// <summary>
/// Compares two snapshots of what Glass Mapper returns, one from before a conversion and one from after it. It does
/// not decide that a difference is fine.
/// </summary>
public static class SnapshotComparer
{
    /// <summary>Compares two snapshot files.</summary>
    /// <param name="before">The snapshot from before the conversion.</param>
    /// <param name="after">The snapshot from after the conversion.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    /// <exception cref="SnapshotFormatException">A file is not a valid snapshot.</exception>
    public static ComparisonResult Compare(string before, string after, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(before);
        ArgumentException.ThrowIfNullOrEmpty(after);
        var first = Snapshot.Load(before);
        var second = Snapshot.Load(after);

        var settings = new List<SettingDifference>();
        foreach (var (name, old, now) in new[]
        {
            ("database", first.Database, second.Database),
            ("language", first.Language, second.Language),
            ("site", first.Site, second.Site),
        })
        {
            if (!old.Equals(now, StringComparison.OrdinalIgnoreCase))
            {
                settings.Add(new SettingDifference(name, old, now));
            }
        }

        var comparison = new Comparison();
        if (settings.Count == 0)
        {
            comparison.Run(first, second, cancellationToken);
        }

        return comparison.ToResult(settings);
    }

    private sealed class Comparison
    {
        private readonly List<ValueDifference> _differences = [];
        private readonly List<ValueDifference> _errors = [];
        private readonly List<UnmatchedEntry> _onlyBefore = [];
        private readonly List<UnmatchedEntry> _onlyAfter = [];
        private readonly List<UnmatchedEntry> _notReturned = [];
        private int _models;
        private int _equalModels;
        private int _items;
        private int _equalItems;
        private int _equalValues;
        private int _cut;
        private int _newProperties;

        // The item that is compared now.
        private string _model = string.Empty;
        private SnapshotItem _item = new(string.Empty, string.Empty, null);

        public void Run(Snapshot first, Snapshot second, CancellationToken cancellationToken)
        {
            var others = second.Models.ToDictionary(model => model.Name, StringComparer.Ordinal);
            foreach (var model in first.Models.OrderBy(model => model.Name, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (others.Remove(model.Name, out var other))
                {
                    CompareModel(model, other);
                }
                else
                {
                    _onlyBefore.Add(new UnmatchedEntry(model.Name, null));
                }
            }

            _onlyAfter.AddRange(others.Keys.Order(StringComparer.Ordinal).Select(name => new UnmatchedEntry(name, null)));
        }

        public ComparisonResult ToResult(IReadOnlyList<SettingDifference> settings) => new()
        {
            Settings = settings,
            Differences = _differences,
            OnlyBefore = _onlyBefore,
            OnlyAfter = _onlyAfter,
            SameErrors = _errors,
            NotReturned = _notReturned,
            Models = _models,
            EqualModels = _equalModels,
            Items = _items,
            EqualItems = _equalItems,
            EqualValues = _equalValues,
            Cut = _cut,
            NewProperties = _newProperties,
        };

        private void CompareModel(SnapshotModel first, SnapshotModel second)
        {
            _models++;
            _model = first.Name;
            var before = _differences.Count + _onlyBefore.Count + _onlyAfter.Count;
            var others = second.Items.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var item in first.Items)
            {
                if (others.Remove(item.Id, out var other))
                {
                    CompareItem(item, other);
                }
                else
                {
                    _onlyBefore.Add(new UnmatchedEntry(_model, item.Path));
                }
            }

            _onlyAfter.AddRange(second.Items.Where(item => others.ContainsKey(item.Id)).Select(item => new UnmatchedEntry(_model, item.Path)));
            if (_differences.Count + _onlyBefore.Count + _onlyAfter.Count == before)
            {
                _equalModels++;
            }
        }

        private void CompareItem(SnapshotItem first, SnapshotItem second)
        {
            _items++;
            _item = first;
            var before = _differences.Count;
            if (first.Properties == null && second.Properties == null)
            {
                _notReturned.Add(new UnmatchedEntry(_model, first.Path));
            }
            else if (first.Properties == null || second.Properties == null)
            {
                Differ("(the item)", "(the item)", Returned(first), Returned(second));
            }
            else
            {
                CompareObjects(first.Properties, second.Properties, string.Empty, string.Empty);
            }

            if (_differences.Count == before)
            {
                _equalItems++;
            }

            static string Returned(SnapshotItem item) => item.Properties == null ? "not returned" : "returned";
        }

        private void CompareObjects(ObjectNode first, ObjectNode second, string property, string at)
        {
            var others = second.Properties.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            foreach (var (name, node) in first.Properties)
            {
                var (inner, innerAt) = property.Length == 0 ? (name, name) : ($"{property}.{name}", $"{at}.{name}");
                if (others.Remove(name, out var other))
                {
                    CompareNodes(node, other, inner, innerAt);
                }
                else
                {
                    Differ(inner, innerAt, Describe(node), "no property");
                }
            }

            _newProperties += others.Count;
        }

        private void CompareNodes(SnapshotNode first, SnapshotNode second, string property, string at)
        {
            switch (first, second)
            {
                case (ValueNode old, ValueNode now) when old.Value == now.Value:
                    _equalValues++;
                    break;
                case (ObjectNode old, ObjectNode now):
                    CompareObjects(old, now, property, at);
                    break;
                case (ListNode old, ListNode now):
                    if (old.Elements.Count != now.Elements.Count)
                    {
                        Differ(property, at, Describe(old), Describe(now));
                    }

                    for (var index = 0; index < Math.Min(old.Elements.Count, now.Elements.Count); index++)
                    {
                        CompareNodes(old.Elements[index], now.Elements[index], $"{property}[]", string.Create(CultureInfo.InvariantCulture, $"{at}[{index}]"));
                    }

                    break;
                case (ErrorNode old, ErrorNode now) when old.Message == now.Message:
                    _errors.Add(new ValueDifference(_model, property, _item.Id, _item.Path, at, Describe(old), Describe(now)));
                    break;
                case (CutNode, CutNode):
                    _cut++;
                    break;
                default:
                    Differ(property, at, Describe(first), Describe(second));
                    break;
            }
        }

        private void Differ(string property, string at, string before, string after)
            => _differences.Add(new ValueDifference(_model, property, _item.Id, _item.Path, at, before, after));

        private static string Describe(SnapshotNode node) => node switch
        {
            ValueNode { Value: null } => "null",
            ValueNode value => Quote(value.Value!),
            ObjectNode => "an object",
            ListNode list => string.Create(CultureInfo.InvariantCulture, $"a list of {list.Elements.Count}"),
            ErrorNode error => "error: " + OneLine(error.Message),
            _ => "cut",
        };

        private static string Quote(string value) => $"\"{OneLine(value)}\"";

        // A value with line breaks or other control characters stays on one line, and they stay visible.
        private static string OneLine(string value)
        {
            var text = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                _ = character switch
                {
                    '\r' => text.Append("\\r"),
                    '\n' => text.Append("\\n"),
                    '\t' => text.Append("\\t"),
                    _ when char.IsControl(character) => text.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}"),
                    _ => text.Append(character),
                };
            }

            return text.ToString();
        }
    }
}
