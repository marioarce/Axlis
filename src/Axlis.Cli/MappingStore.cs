using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;

namespace Axlis.Cli;

/// <summary>Finds the mapping file and the files that it names.</summary>
internal static class MappingStore
{
    /// <summary>Reads the mapping file. Without one, the message says what to run.</summary>
    public static MappingFile Load(string file)
        => File.Exists(file)
            ? MappingFile.Load(file)
            : throw new CommandException($"The mapping file '{file}' does not exist. Run 'axlis migrate map' first.");

    /// <summary>
    /// Scans the folder of the mapping file. Confirmed classes, chosen classes and <paramref name="more"/> count as models.
    /// </summary>
    public static ScanReport Scan(MappingFile mapping, string file, CancellationToken cancellationToken, params string[] more)
        => CodeScanner.ScanFolder(FromStoredPath(mapping.Source, file), GetConfirmed(mapping.Models).Concat(mapping.Implementations.Select(choice => choice.Class)).Concat(more), cancellationToken);

    /// <summary>The names of the models that a person confirmed.</summary>
    public static IEnumerable<string> GetConfirmed(IEnumerable<MappedModel> models)
        => models.Where(model => model.State == MappingState.Confirmed).Select(model => model.Model);

    /// <summary>The path to write into the mapping file. It is in source control, so it has to work on every computer.</summary>
    public static string ToStoredPath(string path, string file)
        => Path.GetRelativePath(GetFolder(file), Path.GetFullPath(path)).Replace('\\', '/');

    /// <summary>The full path for a path in the mapping file.</summary>
    public static string FromStoredPath(string path, string file) => Path.GetFullPath(path, GetFolder(file));

    private static string GetFolder(string file) => Path.GetDirectoryName(Path.GetFullPath(file))!;
}
