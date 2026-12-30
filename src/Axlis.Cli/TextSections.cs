using System.Text;

namespace Axlis.Cli;

/// <summary>The layout that all commands use for people.</summary>
internal static class TextSections
{
    /// <summary>Adds a title and its lines, or "none" without lines.</summary>
    public static void AddSection(this StringBuilder text, string title, IEnumerable<string> lines)
    {
        text.Append('\n').Append(title).Append('\n');
        foreach (var line in lines.DefaultIfEmpty("none"))
        {
            text.Append("  ").Append(line).Append('\n');
        }
    }
}
