using System.Reflection;
using Axlis.Cli;
using Axlis.Mcp.Commands;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axlis.Mcp;

/// <summary>Sets up the MCP server of the migration kit.</summary>
public static class MigrationServer
{
    /// <summary>The settings of the server, with its tools.</summary>
    /// <param name="root">The folder that the server works in. Paths outside it are refused.</param>
    /// <param name="allowDecisions">Whether to offer the tools that record a decision about a template.</param>
    /// <param name="allowApply">Whether to offer the tool that writes converted classes.</param>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static McpServerOptions CreateOptions(string root, bool allowDecisions = false, bool allowApply = false)
    {
        // It lives as long as the server, and holds no handle of the system.
        var runner = new CommandRunner(CommandLine.Run);
        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "axlis-mcp", Version = Version },
            ToolCollection = [.. new MigrationTools(new RootFolder(root), runner).Create(allowDecisions, allowApply)],
        };
    }

    internal static string Version
        => typeof(MigrationServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
