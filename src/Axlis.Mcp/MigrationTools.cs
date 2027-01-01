using System.ComponentModel;
using System.Globalization;
using Axlis.Cli;
using Axlis.Mcp.Commands;
using Axlis.Migration.Mapping;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axlis.Mcp;

/// <summary>
/// The <c>axlis migrate</c> commands as tools. Each one checks its values and passes them to the command line, which
/// has all the rules.
/// </summary>
internal sealed class MigrationTools(RootFolder root, CommandRunner runner)
{
    private const string StartLine = "The first line of the report to show, for the next part of a long one.";

    private const string Folder = "The folder, from the folder that the server works in.";

    private const string MappingPath = "The mapping file. The default is axlis-migration.json.";

    private const string Model = "The name of the class with its namespace.";

    public IEnumerable<McpServerTool> Create(bool allowDecisions, bool allowApply)
    {
        yield return Tool("migrate_scan", Scan, "Counts the model classes of a folder and lists what needs a closer look.", readOnly: true);
        yield return Tool("migrate_catalog", Catalog, "Writes the template catalog from the serialized items of a folder.");
        yield return Tool("migrate_map", Map, "Finds the template of each model and writes the mapping file. It keeps the decisions of people.");
        yield return Tool("migrate_plan", Plan, "Lists the batches in which to convert the models.", readOnly: true);
        yield return Tool("migrate_status", Status, "Counts how many models are converted.", readOnly: true);
        yield return Tool("migrate_check", Check, "Compares the converted classes with the template catalog.", readOnly: true);
        yield return Tool(
            "migrate_compare", Compare, "Compares two snapshots of what Glass Mapper returns, from before and after a conversion.", readOnly: true);
        yield return Tool(
            "migrate_convert_preview", Preview, "Shows how classes would be converted, by default the next batch. It writes nothing.", readOnly: true);

        if (allowDecisions)
        {
            yield return Tool(
                "migrate_map_confirm", Confirm, "Records the template of a model. A person has to agree to this model and this template first.");
            yield return Tool(
                "migrate_map_skip", Skip, "Records that a model is not converted. A person has to agree to skipping this model first.");
        }

        if (allowApply)
        {
            yield return Tool(
                "migrate_convert_apply",
                Apply,
                "Writes the converted classes into the source files. A person has to see the preview and agree to these classes first.",
                destructive: true);
        }
    }

    private static McpServerTool Tool(string name, Delegate method, string description, bool readOnly = false, bool destructive = false)
        => new RequiredValuesTool(McpServerTool.Create(method, new McpServerToolCreateOptions
        {
            Name = name,
            Description = description,
            ReadOnly = readOnly,
            Destructive = destructive,
            // A second call with the same values gives the same files.
            Idempotent = true,
            OpenWorld = false,
        }));

    private Task<CallToolResult> Scan(
        [Description(Folder)] string folder,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["scan", PathOf(folder)], startLine, cancellationToken);

    private Task<CallToolResult> Catalog(
        [Description("The folder with the serialized items.")] string folder,
        [Description("The catalog to write. The default is templates.json.")] string? output = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["catalog", PathOf(folder), "--output", PathOf(output ?? "templates.json")], startLine, cancellationToken);

    private Task<CallToolResult> Map(
        [Description("The folder with the code.")] string folder,
        [Description("The template catalog.")] string catalog,
        [Description(MappingPath)] string? file = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["map", PathOf(folder), "--catalog", PathOf(catalog), "--file", PathOf(file ?? MappingFile.DefaultName)], startLine, cancellationToken);

    private Task<CallToolResult> Plan(
        [Description(MappingPath)] string? file = null,
        [Description("The most models in a batch.")] int? size = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(
            () => ["plan", .. FileOf(file), .. size is { } most ? new[] { "--size", most.ToString(CultureInfo.InvariantCulture) } : []],
            startLine,
            cancellationToken);

    private Task<CallToolResult> Status(
        [Description(MappingPath)] string? file = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["status", .. FileOf(file)], startLine, cancellationToken);

    private Task<CallToolResult> Check(
        [Description(MappingPath)] string? file = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["check", .. FileOf(file)], startLine, cancellationToken);

    private Task<CallToolResult> Compare(
        [Description("The snapshot from before the conversion.")] string before,
        [Description("The snapshot from after the conversion.")] string after,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["compare", PathOf(before), PathOf(after)], startLine, cancellationToken);

    private Task<CallToolResult> Preview(
        [Description("The classes, with their namespaces. Without them, the next batch of the plan.")] string[]? models = null,
        [Description(MappingPath)] string? file = null,
        [Description(StartLine)] int startLine = 1,
        CancellationToken cancellationToken = default)
        => Run(() => ["convert", .. (models ?? []).Select(Value), .. FileOf(file)], startLine, cancellationToken);

    private Task<CallToolResult> Confirm(
        [Description(Model)] string model,
        [Description("The ID or the full path of the template.")] string template,
        [Description(MappingPath)] string? file = null,
        CancellationToken cancellationToken = default)
        => Run(() => ["map", "confirm", Value(model), Value(template), .. FileOf(file)], 1, cancellationToken, canContinue: false);

    private Task<CallToolResult> Skip(
        [Description(Model)] string model,
        [Description(MappingPath)] string? file = null,
        CancellationToken cancellationToken = default)
        => Run(() => ["map", "skip", Value(model), .. FileOf(file)], 1, cancellationToken, canContinue: false);

    // No next part here: a second run would change nothing and report something else.
    private Task<CallToolResult> Apply(
        [Description("The classes that the person saw in the preview, with their namespaces.")] string[] models,
        [Description(MappingPath)] string? file = null,
        CancellationToken cancellationToken = default)
        => Run(
            () => models.Length == 0
                // Without names the command takes the next batch, which can be another one than the person saw.
                ? throw new RefusedException("Name the classes to convert.")
                : ["convert", .. models.Select(Value), .. FileOf(file), "--apply"],
            1,
            cancellationToken,
            canContinue: false);

    private async Task<CallToolResult> Run(Func<string[]> arguments, int startLine, CancellationToken cancellationToken, bool canContinue = true)
    {
        string[] args;
        try
        {
            args = ["migrate", .. arguments()];
        }
        catch (Exception exception) when (exception is RefusedException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return CommandRunner.Result($"The call is refused. {exception.Message}\n", isError: true);
        }

        return await runner.RunAsync(args, startLine, canContinue, cancellationToken).ConfigureAwait(false);
    }

    // The command line reads a value that starts with "-" as an option, so a model "--apply" would write files.
    private static string Value(string value)
        => string.IsNullOrWhiteSpace(value) ? throw new RefusedException("A value is empty.")
            : value.StartsWith('-') ? throw new RefusedException($"'{value}' starts with '-'.")
            : value;

    private string PathOf(string path) => root.Resolve(Value(path));

    // The mapping file names the code and the catalog, and they have to be inside the root too.
    private string[] FileOf(string? file)
    {
        var path = PathOf(file ?? MappingFile.DefaultName);
        if (File.Exists(path))
        {
            try
            {
                var mapping = MappingFile.Load(path);
                var folder = Path.GetDirectoryName(path)!;
                root.Require(mapping.Source, folder);
                root.Require(mapping.Catalog, folder);
            }
            catch (MappingFormatException exception)
            {
                throw new RefusedException(exception.Message);
            }
        }

        return ["--file", path];
    }
}
