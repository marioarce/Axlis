using System.Reflection;
using Axlis.Migration.Scanning;

namespace Axlis.Cli;

/// <summary>Reads the arguments and runs the command.</summary>
public static class CommandLine
{
    /// <summary>The command ended normally. A scan that lists unclear code also ends normally.</summary>
    public const int Success = 0;

    /// <summary>The command could not do its work, for example because a file cannot be read.</summary>
    public const int Failed = 1;

    /// <summary>The arguments are not valid.</summary>
    public const int InvalidArguments = 2;

    private const string Help = """
        Usage:
          axlis migrate scan <folder> [--json]

        Counts the model classes in the C# files of a folder, by library, with their property
        types, their own logic and the calls to the old library. Lists what the code alone does
        not answer. It only reads.

        Options:
          --json       Writes the result as JSON.
          -h, --help   Shows this text.
          --version    Shows the version.

        Exit codes:
          0  The scan is complete, also when it lists unclear code.
          1  The scan failed.
          2  The arguments are not valid.

        """;

    /// <summary>Runs a command.</summary>
    /// <param name="args">The arguments, without the name of the program.</param>
    /// <param name="output">Gets the result.</param>
    /// <param name="error">Gets error messages.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        if (args is ["--version"])
        {
            output.WriteLine(GetVersion());
            return Success;
        }

        if (args.Any(arg => arg is "-h" or "--help"))
        {
            output.Write(Help);
            return Success;
        }

        if (args is not ["migrate", "scan", .. var rest])
        {
            return RejectArguments(error, args.Length == 0 ? "No command." : $"Unknown command '{string.Join(' ', args)}'.");
        }

        if (rest.FirstOrDefault(arg => arg.StartsWith('-') && arg != "--json") is { } unknown)
        {
            return RejectArguments(error, $"Unknown option '{unknown}'.");
        }

        if (rest.Where(arg => arg != "--json").ToArray() is not [var folder] || string.IsNullOrWhiteSpace(folder))
        {
            return RejectArguments(error, "The command needs one folder.");
        }

        return Scan(folder, asJson: rest.Contains("--json"), output, error, cancellationToken);
    }

    private static int Scan(string folder, bool asJson, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        try
        {
            var report = CodeScanner.ScanFolder(folder, cancellationToken);
            output.Write(asJson ? ReportWriter.ToJson(report) : ReportWriter.ToText(report));
            return Success;
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("The scan was stopped.");
            return Failed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"The scan failed. {exception.Message}");
            return Failed;
        }
    }

    private static int RejectArguments(TextWriter error, string message)
    {
        error.WriteLine($"{message} Run 'axlis --help' for the usage.");
        return InvalidArguments;
    }

    private static string GetVersion()
        => typeof(CommandLine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
