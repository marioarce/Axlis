using System.Globalization;
using System.Text;
using Axlis.Migration.Comparing;

namespace Axlis.Cli;

/// <summary>Compares two snapshots of what Glass Mapper returns. It changes nothing.</summary>
internal static class CompareCommand
{
    private const int SchemaVersion = 1;

    // The examples under each model and property. The rest is counted.
    private const int Examples = 3;

    // A longer text is shortened around the first difference.
    private const int Longest = 100;

    private const int Before = 30;

    public static (string Text, bool HasDifferences) Compare(string before, string after, bool asJson, CancellationToken cancellationToken)
    {
        var result = SnapshotComparer.Compare(before, after, cancellationToken);
        return (asJson ? ToJson(result) : ToText(result), result.HasDifferences);
    }

    private static string ToJson(ComparisonResult result) => JsonText.Write(new
    {
        SchemaVersion,
        result.Settings,
        result.Models,
        result.EqualModels,
        result.Items,
        result.EqualItems,
        result.EqualValues,
        result.Cut,
        result.NewProperties,
        result.Differences,
        result.OnlyBefore,
        result.OnlyAfter,
        result.SameErrors,
        result.NotReturned,
    });

    private static string ToText(ComparisonResult result)
    {
        var text = new StringBuilder();
        if (result.Settings.Count > 0)
        {
            text.Append("Not compared: the snapshots were made with different settings.\n");
            foreach (var setting in result.Settings)
            {
                text.Append(CultureInfo.InvariantCulture, $"  {setting.Name}: '{setting.Before}' before, '{setting.After}' after\n");
            }

            return text.ToString();
        }

        text.Append(CultureInfo.InvariantCulture, $"Equal models: {result.EqualModels} of {result.Models}\n");
        text.Append(CultureInfo.InvariantCulture, $"Equal items: {result.EqualItems} of {result.Items}\n");
        text.Append(CultureInfo.InvariantCulture, $"Equal values: {result.EqualValues}\n");
        text.Append(CultureInfo.InvariantCulture, $"Cut, so not compared: {result.Cut}\n");
        text.Append(CultureInfo.InvariantCulture, $"Properties only in the second file: {result.NewProperties}\n");

        AddGroups(text, "Differences", result.Differences, difference =>
            $"{difference.At}\n        before: {Shorten(difference.Before, difference.After)}\n        after:  {Shorten(difference.After, difference.Before)}");
        AddUnmatched(text, "Only in the first file", result.OnlyBefore);
        AddUnmatched(text, "Only in the second file", result.OnlyAfter);
        AddGroups(text, "Errors that are the same in both, so not tested", result.SameErrors, error =>
            $"{error.At}\n        {Shorten(error.Before, error.Before)}");
        AddUnmatched(text, "Not returned by Glass Mapper both times, so not tested", result.NotReturned);
        if (!result.HasDifferences)
        {
            text.Append("\nNo differences.\n");
        }

        return text.ToString();
    }

    private static void AddGroups(StringBuilder text, string title, IReadOnlyList<ValueDifference> differences, Func<ValueDifference, string> show)
    {
        if (differences.Count == 0)
        {
            return;
        }

        text.AddSection($"{title}: {differences.Count}", differences
            .GroupBy(difference => (difference.Model, difference.Property))
            .OrderBy(group => group.Key.Model, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Property, StringComparer.Ordinal)
            .Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key.Model}.{group.Key.Property}: {group.Count()}")
                + string.Concat(group.Take(Examples).Select(difference => $"\n      {difference.ItemPath} {show(difference)}"))
                + (group.Count() > Examples ? string.Create(CultureInfo.InvariantCulture, $"\n      and {group.Count() - Examples} more") : string.Empty)));
    }

    private static void AddUnmatched(StringBuilder text, string title, IReadOnlyList<UnmatchedEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        text.AddSection($"{title}: {entries.Count}", entries
            .GroupBy(entry => entry.Model)
            .Select(group =>
            {
                var items = group.Where(entry => entry.ItemPath != null).ToList();
                return items.Count == 0
                    ? $"{group.Key} (the whole model)"
                    : string.Create(CultureInfo.InvariantCulture, $"{group.Key}: {items.Count}")
                        + string.Concat(items.Take(Examples).Select(entry => $"\n      {entry.ItemPath}"))
                        + (items.Count > Examples ? string.Create(CultureInfo.InvariantCulture, $"\n      and {items.Count - Examples} more") : string.Empty);
            }));
    }

    // The part around the first place where the text differs from the other one.
    private static string Shorten(string text, string other)
    {
        if (text.Length <= Longest)
        {
            return text;
        }

        var first = 0;
        while (first < text.Length && first < other.Length && text[first] == other[first])
        {
            first++;
        }

        var start = Math.Clamp(first - Before, 0, text.Length - Longest);
        var end = start + Longest;

        // A pair of UTF-16 units stays together.
        start += start > 0 && char.IsLowSurrogate(text[start]) ? 1 : 0;
        end -= end < text.Length && char.IsLowSurrogate(text[end]) ? 1 : 0;
        return (start > 0 ? "..." : string.Empty) + text[start..end] + (end < text.Length ? "..." : string.Empty);
    }
}
