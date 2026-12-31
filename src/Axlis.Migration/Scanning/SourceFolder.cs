using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the files of a folder.</summary>
internal static class SourceFolder
{
    /// <summary>Parses all <c>.cs</c> files, in the order of their paths. The path of a tree starts at the folder.</summary>
    public static List<SyntaxTree> Parse(string folder, CancellationToken cancellationToken)
    {
        var trees = new List<SyntaxTree>();
        foreach (var file in FindFiles(folder, ".cs"))
        {
            using var stream = File.OpenRead(Path.Combine(folder, file));
            trees.Add(CSharpSyntaxTree.ParseText(
                SourceText.From(stream),
                new CSharpParseOptions(LanguageVersion.Latest),
                file,
                cancellationToken));
        }

        return trees;
    }

    /// <summary>
    /// Finds the files with an extension, in the order of their paths. The paths start at the folder and have
    /// <c>/</c> as separator.
    /// </summary>
    public static List<string> FindFiles(string folder, string extension)
        => EnumerateFiles(folder)
            .Where(file => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<string> EnumerateFiles(string folder)
    {
        var pending = new Stack<string>([folder]);
        while (pending.TryPop(out var current))
        {
            // A link can lead to a file of another project, which 'convert' would then rewrite.
            foreach (var file in Directory.EnumerateFiles(current).Where(file => !IsLink(file)))
            {
                yield return file;
            }

            foreach (var child in new DirectoryInfo(current).EnumerateDirectories().Where(child => !IsSkipped(child)))
            {
                pending.Push(child.FullName);
            }
        }
    }

    /// <summary>
    /// Whether a file or folder is a link. The attribute of a reparse point does not say that for files, because
    /// the files of a cloud drive can have it too.
    /// </summary>
    public static bool IsLink(string path) => new FileInfo(path).LinkTarget != null;

    private static bool IsSkipped(DirectoryInfo folder)
        => folder.Name.StartsWith('.')
            || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)
            || folder.Name.ToLowerInvariant() switch
            {
                "bin" or "obj" or "node_modules" => true,
                "packages" => IsPackageFolder(folder),
                _ => false,
            };

    // A folder with this name can also hold the source code of the project.
    private static bool IsPackageFolder(DirectoryInfo folder)
        => folder.EnumerateDirectories().Any(package => package.EnumerateFiles("*.nupkg").Any());
}
