namespace Axlis.Mcp;

/// <summary>The folder that the server works in. A path outside it is refused.</summary>
internal sealed class RootFolder
{
    private static readonly StringComparison Comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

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

    // A link inside the root can point outside of it, so the check is about where a path really leads.
    private static string FollowLinks(string path)
    {
        var current = Path.GetPathRoot(path)!;
        foreach (var part in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var info = new FileInfo(current);
            if (info.LinkTarget != null)
            {
                current = info.ResolveLinkTarget(returnFinalTarget: true)!.FullName;
            }
        }

        return current;
    }
}

/// <summary>The server does not run a call. The message says why.</summary>
internal sealed class RefusedException(string message) : Exception(message);
