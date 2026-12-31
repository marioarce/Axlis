using System.Globalization;
using System.Text;

namespace Axlis.Migration.Converting;

/// <summary>
/// Writes changes to a text as a unified diff. It only compares the lines that a change touches, so the cost does
/// not grow with the size of the file times the size of the file.
/// </summary>
internal static class UnifiedDiff
{
    private const int Context = 3;

    // Marks a last line without a new line, so it differs from the same line with one.
    private const char NoNewLine = '\0';

    public static string Write(string file, string text, IReadOnlyList<(int Start, int End, string Text)> edits)
    {
        var lines = Compare(text, edits);
        var result = new StringBuilder($"--- a/{file}\n+++ b/{file}\n");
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
            result.Append(CultureInfo.InvariantCulture, $"@@ -{oldLine},{oldCount} +{newLine},{newCount} @@\n");
            foreach (var (kind, line) in part)
            {
                result.Append(kind).Append(line.TrimEnd(NoNewLine)).Append('\n');
                if (line.EndsWith(NoNewLine))
                {
                    result.Append("\\ No newline at end of file\n");
                }
            }

            (oldLine, newLine, index) = (oldLine + oldCount, newLine + newCount, end);
        }

        return result.ToString();
    }

    // All lines of both texts in order. Changes that share a line are compared together.
    private static List<(char Kind, string Text)> Compare(string text, IReadOnlyList<(int Start, int End, string Text)> edits)
    {
        var lines = new List<(char Kind, string Text)>();
        var sorted = edits.OrderBy(edit => edit.Start).ThenBy(edit => edit.End).ToList();
        var position = 0;
        for (var index = 0; index < sorted.Count;)
        {
            var from = sorted[index].Start == 0 ? 0 : text.LastIndexOf('\n', sorted[index].Start - 1) + 1;
            var to = EndOfLines(text, sorted[index]);
            var part = new TextEdits();
            for (; index < sorted.Count && (sorted[index].Start < to || to == from); index++)
            {
                var (start, end, replacement) = sorted[index];
                to = Math.Max(to, EndOfLines(text, sorted[index]));
                part.Replace(start - from, end - from, replacement);
            }

            lines.AddRange(Split(text[position..from], false).Select(line => (' ', line)));
            var before = text[from..to];
            var atEnd = to == text.Length;
            lines.AddRange(CompareLines(Split(before, atEnd), Split(part.Apply(before), atEnd)));
            position = to;
        }

        lines.AddRange(Split(text[position..], true).Select(line => (' ', line)));
        return lines;
    }

    // Where the last line that a change touches ends, with its line ending.
    private static int EndOfLines(string text, (int Start, int End, string Text) edit)
    {
        if (edit.End > edit.Start && text[edit.End - 1] == '\n')
        {
            return edit.End;
        }

        var found = text.IndexOf('\n', edit.End);
        return found < 0 ? text.Length : found + 1;
    }

    private static string[] Split(string text, bool atEnd)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (lines[^1].Length == 0)
        {
            return lines[..^1];
        }

        if (atEnd)
        {
            lines[^1] += NoNewLine;
        }

        return lines;
    }

    // The longest run of lines that both parts have. The equal start and end are left out of the table.
    private static List<(char Kind, string Text)> CompareLines(string[] before, string[] after)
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
