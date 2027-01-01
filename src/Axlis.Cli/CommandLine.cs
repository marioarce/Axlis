using System.Globalization;
using System.Reflection;
using Axlis.Migration.Catalog;
using Axlis.Migration.Comparing;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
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
          axlis migrate catalog <folder> [--output <file>]
          axlis migrate map <folder> --catalog <file> [--file <file>] [--json]
          axlis migrate map confirm <model> <template ID or path> [--file <file>]
          axlis migrate map skip <model> [--file <file>]
          axlis migrate plan [--file <file>] [--size <number>] [--json]
          axlis migrate status [--file <file>] [--json]
          axlis migrate convert [<model> ...] [--file <file>] [--apply] [--json]
          axlis migrate check [--file <file>] [--json]
          axlis migrate compare <before.json> <after.json> [--json]

        scan     Counts the model classes in the C# files of a folder, by library, with their
                 property types, their own logic and the calls to the old library. Lists what the
                 code alone does not answer. It only reads.
        catalog  Writes the template catalog from the serialized items of a folder (Unicorn,
                 Sitecore CLI or TDS). It never replaces a file that is not a catalog.
        map      Finds the template of each model and writes the mapping file. Keeps the decisions
                 that are already in the file. It never changes code.
        confirm  Records the template that a person chose for a model.
        skip     Records that a model is not to be converted.
        plan     Puts the models of the mapping file in batches, in the order to convert them.
                 It only reads.
        status   Counts how many models are converted. It only reads.
        convert  Rewrites Glass Mapper classes to Axlis.ORM classes, by default those of the next
                 batch of the plan. It shows the changes, and writes them only with --apply.
        check    Compares the Axlis.ORM classes with the template catalog, and lists what still
                 needs the old library. It only reads.
        compare  Compares two snapshots of what Glass Mapper returns for the models, one from before
                 a conversion and one from after it, and lists the differences. It only reads.

        Options:
          --catalog <file>  The template catalog.
          --output <file>   The catalog to write. The default is templates.json in the current folder.
          --file <file>     The mapping file. The default is axlis-migration.json in the current folder.
          --size <number>   The most models in a batch. The default is 10.
          --apply           Writes the converted files.
          --json            Writes the result as JSON.
          -h, --help        Shows this text.
          --version         Shows the version.

        Exit codes:
          0  The command is complete, also when it lists something that a person has to check.
          1  The command failed, 'check' found an error, or 'compare' found a difference.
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

        try
        {
            // 'check' is made for build pipelines, so an error in the code fails it.
            if (args is ["migrate", "check", .. var rest])
            {
                var (text, hasErrors) = Check(Arguments.Parse(rest, "--file=", "--json"), cancellationToken);
                output.Write(text);
                return hasErrors ? Failed : Success;
            }

            // 'compare' is a check too: a difference fails it.
            if (args is ["migrate", "compare", .. var files])
            {
                var (report, differs) = Compare(Arguments.Parse(files, "--json"), cancellationToken);
                output.Write(report);
                return differs ? Failed : Success;
            }

            output.Write(Run(args, cancellationToken));
            return Success;
        }
        catch (ArgumentsException exception)
        {
            error.WriteLine($"{exception.Message} Run 'axlis --help' for the usage.");
            return InvalidArguments;
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("The command was stopped.");
            return Failed;
        }
        catch (Exception exception) when (exception
            is CommandException or CatalogFormatException or SnapshotFormatException or MappingFormatException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error.WriteLine($"The command failed. {exception.Message}");
            return Failed;
        }
    }

    private static string Run(string[] args, CancellationToken cancellationToken) => args switch
    {
        ["migrate", "scan", .. var rest] => Scan(Arguments.Parse(rest, "--json"), cancellationToken),
        ["migrate", "catalog", .. var rest] => Catalog(Arguments.Parse(rest, "--output="), cancellationToken),
        ["migrate", "map", "confirm", .. var rest] => Confirm(Arguments.Parse(rest, "--file="), cancellationToken),
        ["migrate", "map", "skip", .. var rest] => Skip(Arguments.Parse(rest, "--file="), cancellationToken),
        ["migrate", "map", .. var rest] => Map(Arguments.Parse(rest, "--catalog=", "--file=", "--json"), cancellationToken),
        ["migrate", "plan", .. var rest] => Plan(Arguments.Parse(rest, "--file=", "--size=", "--json"), cancellationToken),
        ["migrate", "status", .. var rest] => ShowStatus(Arguments.Parse(rest, "--file=", "--json"), cancellationToken),
        ["migrate", "convert", .. var rest] => Convert(Arguments.Parse(rest, "--file=", "--apply", "--json"), cancellationToken),
        [] => throw new ArgumentsException("No command."),
        _ => throw new ArgumentsException($"Unknown command '{string.Join(' ', args)}'."),
    };

    private static string Scan(Arguments arguments, CancellationToken cancellationToken)
    {
        var report = CodeScanner.ScanFolder(GetValues(arguments, 1, "The command needs one folder.")[0], cancellationToken);
        return arguments.Has("--json") ? ReportWriter.ToJson(report) : ReportWriter.ToText(report);
    }

    private static string Catalog(Arguments arguments, CancellationToken cancellationToken)
    {
        var folder = GetValues(arguments, 1, "The command needs one folder.")[0];
        return CatalogCommand.Write(folder, arguments.Get("--output") ?? CatalogCommand.DefaultName, cancellationToken);
    }

    private static string Map(Arguments arguments, CancellationToken cancellationToken)
    {
        var folder = GetValues(arguments, 1, "The command needs one folder.")[0];
        var catalog = arguments.Get("--catalog") ?? throw new ArgumentsException("The command needs the option '--catalog'.");
        return MapCommand.Map(folder, catalog, GetMappingFile(arguments), arguments.Has("--json"), cancellationToken);
    }

    private static string Confirm(Arguments arguments, CancellationToken cancellationToken)
    {
        var values = GetValues(arguments, 2, "The command needs a model and a template.");
        return MapCommand.Confirm(values[0], values[1], GetMappingFile(arguments), cancellationToken);
    }

    private static string Skip(Arguments arguments, CancellationToken cancellationToken)
        => MapCommand.Skip(GetValues(arguments, 1, "The command needs one model.")[0], GetMappingFile(arguments), cancellationToken);

    private static string Plan(Arguments arguments, CancellationToken cancellationToken)
    {
        GetValues(arguments, 0, "The command takes no folder. The mapping file names it.");
        var size = MigrationPlanner.DefaultBatchSize;
        if (arguments.Get("--size") is { } text
            && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size == 0))
        {
            throw new ArgumentsException("The option '--size' needs a number above 0.");
        }

        var file = GetMappingFile(arguments);
        var mapping = MappingStore.Load(file);
        var plan = MigrationPlanner.CreatePlan(MappingStore.Scan(mapping, file, cancellationToken), mapping, size);
        return arguments.Has("--json") ? PlanWriter.ToJson(plan) : PlanWriter.ToText(plan);
    }

    private static string ShowStatus(Arguments arguments, CancellationToken cancellationToken)
    {
        GetValues(arguments, 0, "The command takes no folder. The mapping file names it.");
        var file = GetMappingFile(arguments);
        var mapping = MappingStore.Load(file);
        var status = MigrationPlanner.GetStatus(MappingStore.Scan(mapping, file, cancellationToken), mapping);
        return arguments.Has("--json") ? PlanWriter.ToJson(status) : PlanWriter.ToText(status);
    }

    private static (string Text, bool HasErrors) Check(Arguments arguments, CancellationToken cancellationToken)
    {
        GetValues(arguments, 0, "The command takes no folder. The mapping file names it.");
        return CheckCommand.Check(GetMappingFile(arguments), arguments.Has("--json"), cancellationToken);
    }

    private static (string Text, bool HasDifferences) Compare(Arguments arguments, CancellationToken cancellationToken)
    {
        var files = GetValues(arguments, 2, "The command needs two snapshot files.");
        return CompareCommand.Compare(files[0], files[1], arguments.Has("--json"), cancellationToken);
    }

    private static string Convert(Arguments arguments, CancellationToken cancellationToken)
    {
        var models = GetValues(arguments, arguments.Values.Count, "A model name is empty.");
        return ConvertCommand.Convert(models, GetMappingFile(arguments), arguments.Has("--apply"), arguments.Has("--json"), cancellationToken);
    }

    private static List<string> GetValues(Arguments arguments, int count, string message)
        => arguments.Values.Count == count && !arguments.Values.Any(string.IsNullOrWhiteSpace)
            ? arguments.Values
            : throw new ArgumentsException(message);

    private static string GetMappingFile(Arguments arguments) => arguments.Get("--file") ?? MappingFile.DefaultName;

    private static string GetVersion()
        => typeof(CommandLine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
