using System.Globalization;

namespace Axlis.Mcp.Commands;

/// <summary>The part of a long text that fits in one tool result.</summary>
internal static class OutputPart
{
    public const int MaxLines = 400;

    public const int MaxCharacters = 40_000;

    /// <summary>Takes the lines from <paramref name="startLine"/>, and says what is left out.</summary>
    /// <param name="text">The whole text.</param>
    /// <param name="startLine">The first line to show. The first line of the text is 1.</param>
    /// <param name="canContinue">Whether the caller can ask for the next part.</param>
    public static string Take(string text, int startLine, bool canContinue)
    {
        var lines = text.Split('\n');
        if (lines.Length > 1 && lines[^1].Length == 0)
        {
            lines = lines[..^1];
        }

        if (startLine > lines.Length)
        {
            return string.Create(CultureInfo.InvariantCulture, $"There are only {lines.Length} lines.\n");
        }

        var first = Math.Max(startLine, 1) - 1;
        var (end, length, cut) = (first, 0, false);
        while (end < lines.Length && end - first < MaxLines && length + lines[end].Length < MaxCharacters)
        {
            length += lines[end++].Length + 1;
        }

        // One line that is too long on its own is cut, so that each part moves on.
        if (end == first)
        {
            (end, cut) = (first + 1, true);
        }

        if (first == 0 && end == lines.Length && !cut)
        {
            return text;
        }

        var shown = cut ? lines[first][..(MaxCharacters - 1)] : string.Join('\n', lines[first..end]);
        var note = string.Create(CultureInfo.InvariantCulture, $"Lines {first + 1} to {end} of {lines.Length}.");
        if (cut)
        {
            note += string.Create(CultureInfo.InvariantCulture, $" Line {first + 1} is too long and is cut.");
        }

        if (end < lines.Length)
        {
            note += canContinue
                ? string.Create(CultureInfo.InvariantCulture, $" Call again with startLine {end + 1} for the next part.")
                : " The rest is not shown.";
        }

        return $"{shown}\n[{note}]\n";
    }
}
