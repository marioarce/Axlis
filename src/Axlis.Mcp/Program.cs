using Axlis.Mcp;
using ModelContextProtocol.Server;

const string Help = """
    Usage:
      axlis-mcp [<root folder>] [--allow-decisions] [--allow-apply]

    Offers the 'axlis migrate' commands as tools over standard input and output (Model Context Protocol).

      <root folder>      The folder to work in. The default is the current folder.
      --allow-decisions  Also offers to record the template of a model, or that it is skipped.
      --allow-apply      Also offers to write converted classes into the source files.

    """;

if (args is ["--version"])
{
    Console.WriteLine(MigrationServer.Version);
    return 0;
}

if (args.Any(arg => arg is "-h" or "--help"))
{
    Console.Write(Help);
    return 0;
}

var folders = args.Where(arg => !arg.StartsWith('-')).ToList();
var unknown = args.FirstOrDefault(arg => arg.StartsWith('-') && arg is not ("--allow-decisions" or "--allow-apply"));
if (unknown != null || folders.Count > 1)
{
    Console.Error.WriteLine(unknown != null ? $"Unknown option '{unknown}'." : "Name one root folder only.");
    Console.Error.Write(Help);
    return 2;
}

McpServerOptions options;
try
{
    options = MigrationServer.CreateOptions(
        folders.Count == 1 ? folders[0] : Environment.CurrentDirectory,
        args.Contains("--allow-decisions"),
        args.Contains("--allow-apply"));
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

// Standard output carries the protocol only. The transport takes the stream itself, and all other text goes to the error output.
var transport = new StdioServerTransport(options);
Console.SetOut(Console.Error);
await using var server = McpServer.Create(transport, options);
await server.RunAsync();
return 0;
