namespace Axlis.Mcp;

/// <summary>The folder that the server works in. A path outside it is refused.</summary>
internal sealed class RootFolder
{
    private static readonly StringComparison Comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private const int MostLinks = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    private readonly string _real;

    public RootFolder(string path)
    {
        FullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(FullPath))
        {
            throw new DirectoryNotFoundException($"The root folder '{FullPath}' does not exist.");
        }

        _real = Path.TrimEndingDirectorySeparator(FollowLinks(FullPath));
    }

    public string FullPath { get; }

    /// <summary>The full path of a path from a call. Relative paths start at the root.</summary>
    /// <exception cref="RefusedException">The path leads outside the root.</exception>
    public string Resolve(string path) => Require(path, FullPath);

    /// <summary>The full path of <paramref name="path"/>, which starts at <paramref name="folder"/>.</summary>
    /// <exception cref="RefusedException">The path leads outside the root.</exception>
    public string Require(string path, string folder)
    {
        var full = Path.GetFullPath(path, folder);
        var real = Path.TrimEndingDirectorySeparator(FollowLinks(full));
        var start = Path.EndsInDirectorySeparator(_real) ? _real : _real + Path.DirectorySeparatorChar;
        return real.Equals(_real, Comparison) || real.StartsWith(start, Comparison)
            ? full
            : throw new RefusedException($"'{path}' is outside the folder '{FullPath}', which the server works in.");
    }

    // A link inside the root can point outside of it, so the check is about where a path really leads. The target
    // of a link can go through other links, so its parts are walked in the same way, as the system does it.
    private static string FollowLinks(string path)
    {
        var current = Path.GetPathRoot(path)!;
        var parts = new Stack<string>();
        Push(path[current.Length..]);

        for (var links = 0; parts.TryPop(out var part);)
        {
            if (part is "." or "..")
            {
                current = part == "." ? current : Path.GetDirectoryName(current) ?? current;
                continue;
            }

            var next = Path.Combine(current, part);
            var target = new FileInfo(next).LinkTarget;
            if (target == null)
            {
                current = next;
                continue;
            }

            // Links that lead to each other would never end.
            if (++links > MostLinks)
            {
                throw new RefusedException($"'{path}' goes through more than {MostLinks} links.");
            }

            if (Path.IsPathRooted(target))
            {
                var root = Path.GetPathRoot(target)!;
                current = Path.GetFullPath(root, Path.GetPathRoot(current)!);
                target = target[root.Length..];
            }

            Push(target);
        }

        return current;

        void Push(string rest)
        {
            var found = rest.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            for (var index = found.Length - 1; index >= 0; index--)
            {
                parts.Push(found[index]);
            }
        }
    }
}

/// <summary>The server does not run a call. The message says why.</summary>
internal sealed class RefusedException(string message) : Exception(message);
