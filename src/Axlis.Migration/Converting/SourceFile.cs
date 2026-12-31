using System.Text;

namespace Axlis.Migration.Converting;

/// <summary>Reads a file of code so that it can be written again byte for byte.</summary>
internal static class SourceFile
{
    /// <summary>
    /// Gets the encoding of a file and its text, or <c>null</c> when writing the text would change the bytes, as with a
    /// file in an old code page.
    /// </summary>
    public static (Encoding Encoding, string Text)? Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding[] marked = [new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true)];
        var encoding = marked.FirstOrDefault(candidate => bytes.AsSpan().StartsWith(candidate.Preamble)) ?? new UTF8Encoding(false);
        var text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
        return bytes.AsSpan(encoding.Preamble.Length).SequenceEqual(encoding.GetBytes(text)) ? (encoding, text) : null;
    }
}
