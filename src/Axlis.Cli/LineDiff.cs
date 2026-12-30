using System.Globalization;
using System.Text;

namespace Axlis.Cli;

/// <summary>Writes the difference between two texts as a unified diff.</summary>
internal static class LineDiff
{
    private const int Context = 3;

    public static string Write(string file, string before, string after)
    {
        var lines = Compare(Split(before), Split(after));
        var text = new StringBuilder($"--- a/{file}\n+++ b/{file}\n");
        var (oldLine, newLine, index) = (1, 1, 0);
        while (index < lines.Count)
        {
            var first = lines.FindIndex(index, line => line.Kind != ' ');
            if (first < 0)
            {
                break;
            }

            // A part goes on while the next change is near enough to share its context.
            var last = first;
            for (var next = first + 1; next < lines.Count && next - last <= (2 * Context) + 1; next++)
            {
                if (lines[next].Kind != ' ')
                {
                    last = next;
                }
            }

            var start = Math.Max(index, first - Context);
            var end = Math.Min(lines.Count, last + Context + 1);
            oldLine += start - index;
            newLine += start - index;
            var part = lines.GetRange(start, end - start);
            var oldCount = part.Count(line => line.Kind != '+');
            var newCount = part.Count(line => line.Kind != '-');
            text.Append(CultureInfo.InvariantCulture, $"@@ -{oldLine},{oldCount} +{newLine},{newCount} @@\n");
            part.ForEach(line => text.Append(line.Kind).Append(line.Text).Append('\n'));
            (oldLine, newLine, index) = (oldLine + oldCount, newLine + newCount, end);
        }

        return text.ToString();
    }

    private static string[] Split(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    // The longest run of lines that both texts have. The equal start and end are left out of the table.
    private static List<(char Kind, string Text)> Compare(string[] before, string[] after)
    {
        var head = 0;
        while (head < before.Length && head < after.Length && before[head] == after[head])
        {
            head++;
        }

        var tail = 0;
        while (tail < before.Length - head && tail < after.Length - head && before[^(tail + 1)] == after[^(tail + 1)])
        {
            tail++;
        }

        var (oldCount, newCount) = (before.Length - head - tail, after.Length - head - tail);
        var common = new int[oldCount + 1, newCount + 1];
        for (var i = oldCount - 1; i >= 0; i--)
        {
            for (var j = newCount - 1; j >= 0; j--)
            {
                common[i, j] = before[head + i] == after[head + j]
                    ? common[i + 1, j + 1] + 1
                    : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        var lines = before.Take(head).Select(line => (' ', line)).ToList();
        var (x, y) = (0, 0);
        while (x < oldCount || y < newCount)
        {
            if (x < oldCount && y < newCount && before[head + x] == after[head + y])
            {
                lines.Add((' ', before[head + x]));
                (x, y) = (x + 1, y + 1);
            }
            else if (x < oldCount && (y == newCount || common[x + 1, y] >= common[x, y + 1]))
            {
                lines.Add(('-', before[head + x++]));
            }
            else
            {
                lines.Add(('+', after[head + y++]));
            }
        }

        lines.AddRange(before.Skip(before.Length - tail).Select(line => (' ', line)));
        return lines;
    }
}
