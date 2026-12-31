using System.Text;

namespace Axlis.Migration.Converting;

/// <summary>Collects changes to a text. Everything that no change covers stays as it is.</summary>
internal sealed class TextEdits
{
    private readonly List<(int Start, int End, string Text)> _edits = [];

    /// <summary>The changes.</summary>
    public IReadOnlyList<(int Start, int End, string Text)> All => _edits;

    /// <summary>Puts text at a position. Several texts at one position keep their order.</summary>
    public void Insert(int position, string text) => _edits.Add((position, position, text));

    /// <summary>Replaces a part of the text.</summary>
    public void Replace(int start, int end, string text) => _edits.Add((start, end, text));

    /// <summary>Makes the new text.</summary>
    /// <exception cref="InvalidOperationException">Two changes cover the same text.</exception>
    public string Apply(string text)
    {
        var result = new StringBuilder(text.Length);
        var position = 0;
        foreach (var (start, end, replacement) in _edits.OrderBy(edit => edit.Start).ThenBy(edit => edit.End))
        {
            if (start < position)
            {
                throw new InvalidOperationException($"Two changes cover the text at position {start}.");
            }

            result.Append(text, position, start - position).Append(replacement);
            position = end;
        }

        return result.Append(text, position, text.Length - position).ToString();
    }
}
