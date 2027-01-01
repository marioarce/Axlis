using System.Text;
using Axlis.Migration.Scanning;

namespace Axlis.Migration.Converting;

/// <summary>What happens to a model.</summary>
public enum ConversionState
{
    /// <summary>The class is an Axlis class after the change.</summary>
    Converted,

    /// <summary>There is nothing to do, for example because the class is already an Axlis class.</summary>
    Skipped,

    /// <summary>The class cannot be converted as a whole, so it does not change.</summary>
    Blocked,
}

/// <summary>Something to know about a model.</summary>
/// <param name="Location">The place.</param>
/// <param name="Text">What it is.</param>
public sealed record ConversionNote(CodeLocation Location, string Text);

/// <summary>What happens to one model.</summary>
/// <param name="Model">The name of the model with its namespace.</param>
/// <param name="State">What happens.</param>
/// <param name="Reasons">Why the model is skipped or blocked.</param>
/// <param name="Notes">What a person has to look at after the change.</param>
public sealed record ModelConversion(
    string Model, ConversionState State, IReadOnlyList<ConversionNote> Reasons, IReadOnlyList<ConversionNote> Notes);

/// <summary>A field type that is not known, and the number of fields with it among those of the run.</summary>
/// <param name="Type">The field type.</param>
/// <param name="Fields">The number of fields.</param>
public sealed record UnknownFieldType(string Type, int Fields);

/// <summary>A file with its old and its new text.</summary>
public sealed class ConvertedFile
{
    private readonly Encoding _encoding;

    private readonly IReadOnlyList<(int Start, int End, string Text)> _changes;

    internal ConvertedFile(
        string file, string before, string after, Encoding encoding, IReadOnlyList<(int Start, int End, string Text)> changes)
    {
        _changes = changes;
        File = file;
        Before = before;
        After = after;
        _encoding = encoding;
    }

    /// <summary>The path from the scanned folder, with <c>/</c> as separator.</summary>
    public string File { get; }

    /// <summary>Whether the file is not there yet.</summary>
    public bool IsNew { get; init; }

    /// <summary>The text now.</summary>
    public string Before { get; }

    /// <summary>The new text.</summary>
    public string After { get; }

    /// <summary>The change as a unified diff.</summary>
    public string GetDiff() => IsNew
        ? "--- /dev/null\n" + string.Concat(UnifiedDiff.Write(File, Before, _changes).Split('\n').Skip(1).SkipLast(1).Select(line => line.StartsWith("@@ -1,0 ", StringComparison.Ordinal) ? "@@ -0,0 " + line[8..] + "\n" : line + "\n"))
        : UnifiedDiff.Write(File, Before, _changes);

    /// <summary>The bytes of the new text, with the encoding and the byte order mark that the file has.</summary>
    public byte[] GetBytes() => [.. _encoding.GetPreamble(), .. _encoding.GetBytes(After)];
}

/// <summary>The result of <see cref="ModelConverter"/>. Nothing is written yet. Lists have a fixed order.</summary>
public sealed class ConversionResult
{
    /// <summary>The models, sorted by name.</summary>
    public required IReadOnlyList<ModelConversion> Models { get; init; }

    /// <summary>The files that change, sorted by path.</summary>
    public required IReadOnlyList<ConvertedFile> Files { get; init; }

    /// <summary>The field types that the mapping file can name in <c>fieldTypes</c>, sorted by name.</summary>
    public IReadOnlyList<UnknownFieldType> UnknownFieldTypes { get; init; } = [];

    /// <summary>Writes the files.</summary>
    /// <param name="folder">The folder that was scanned.</param>
    /// <exception cref="IOException">A file cannot be written. The message has the files that were written before.</exception>
    public void Save(string folder)
    {
        var written = new List<string>();
        foreach (var file in Files)
        {
            try
            {
                // A new file never replaces one that is there by now.
                using var stream = new FileStream(Path.Combine(folder, file.File), file.IsNew ? FileMode.CreateNew : FileMode.Create);
                stream.Write(file.GetBytes());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                var others = written.Count == 0 ? "No other file was written." : $"These files were written: {string.Join(", ", written)}.";
                throw new IOException($"The file '{file.File}' cannot be written: {exception.Message} {others}", exception);
            }

            written.Add(file.File);
        }
    }
}
