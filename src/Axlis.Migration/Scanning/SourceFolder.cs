using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Axlis.Migration.Scanning;

/// <summary>Reads the <c>.cs</c> files of a folder.</summary>
internal static class SourceFolder
{
    /// <summary>Parses all files, in the order of their paths. The path of a tree starts at the folder.</summary>
    public static List<SyntaxTree> Parse(string folder, CancellationToken cancellationToken)
    {
        var trees = new List<SyntaxTree>();
        foreach (var file in FindFiles(folder).OrderBy(file => file, StringComparer.Ordinal))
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

    private static IEnumerable<string> FindFiles(string folder)
    {
        var pending = new Stack<string>([folder]);
        while (pending.TryPop(out var current))
        {
            foreach (var file in Directory.EnumerateFiles(current))
            {
                if (Path.GetExtension(file).Equals(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    yield return Path.GetRelativePath(folder, file).Replace('\\', '/');
                }
            }

            foreach (var child in new DirectoryInfo(current).EnumerateDirectories().Where(child => !IsSkipped(child)))
            {
                pending.Push(child.FullName);
            }
        }
    }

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
