using System.Diagnostics;
using System.IO.Pipelines;
using System.Text.Json;
using Axlis.Cli;
using Axlis.Mcp;
using Axlis.Mcp.Commands;
using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Tests.Catalog;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Mcp;

/// <summary>Tests for <c>axlis-mcp</c>, through the client of the SDK.</summary>
public sealed class McpServerTests : IDisposable
{
    private const string Code = """
        using Glass.Mapper.Sc.Configuration.Attributes;

        namespace N
        {
            [SitecoreType(TemplateId = "00000000-0000-0000-0000-000000000001")]
            public class Row
            {
                public virtual string Title { get; set; }
            }
        }
        """;

    private static readonly string[] AlwaysThere =
    [
        "migrate_catalog", "migrate_check", "migrate_compare", "migrate_convert_preview", "migrate_map", "migrate_plan", "migrate_scan", "migrate_status",
    ];

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-mcp-").FullName;

    private string Root => Path.Combine(_folder, "repo");

    private string Source => Path.Combine(Root, "src", "Models.cs");

    /// <summary>A small project with one class and its template.</summary>
    public McpServerTests()
    {
        Directory.CreateDirectory(Path.Combine(Root, "src"));
        File.WriteAllText(Source, Code);
        new TemplateCatalog([Template(1, "Row", fields: Field(101, "Title"))]).Save(Path.Combine(Root, "templates.json"));
    }

    /// <summary>The tools that change decisions or code are there only when the server was started for them.</summary>
    [Theory]
    [InlineData(false, false, new string[0])]
    [InlineData(true, false, new[] { "migrate_map_confirm", "migrate_map_skip" })]
    [InlineData(false, true, new[] { "migrate_convert_apply" })]
    public async Task Tools_DependOnTheOptions(bool decisions, bool apply, string[] more)
    {
        await using var session = await Session.StartAsync(Root, decisions, apply);

        var tools = await session.Client.ListToolsAsync();

        Assert.Equal(AlwaysThere.Concat(more).Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, tool => Assert.False(tool.ProtocolTool.Annotations!.OpenWorldHint));
        Assert.All(tools, tool => Assert.Equal(tool.Name == "migrate_convert_apply", tool.ProtocolTool.Annotations!.DestructiveHint));
    }

    /// <summary>Each tool runs its command.</summary>
    [Fact]
    public async Task Tools_RunTheCommands()
    {
        SampleItems.Write(Path.Combine(Root, "items"), ".yml", SampleItems.Unicorn);
        await using var session = await Session.StartAsync(Root, true, true);

        Assert.Contains("Wrote", await session.TextAsync("migrate_catalog", ("folder", "items"), ("output", "items.json")), StringComparison.Ordinal);
        Assert.Contains("Glass", await session.TextAsync("migrate_scan", ("folder", "src")), StringComparison.Ordinal);
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));
        Assert.Contains("N.Row", await session.TextAsync("migrate_plan", ("size", 1)), StringComparison.Ordinal);
        await session.TextAsync("migrate_status");
        await session.TextAsync("migrate_check");
        await session.TextAsync("migrate_map_skip", ("model", "N.Row"));
        await session.TextAsync("migrate_map_confirm", ("model", "N.Row"), ("template", Id(1).ToString("D")));
        Assert.Contains("Nothing is written", await session.TextAsync("migrate_convert_preview"), StringComparison.Ordinal);
        Assert.Equal(Code, File.ReadAllText(Source));
        Assert.Contains("Written: 1 file", await session.TextAsync("migrate_convert_apply", ("models", new[] { "N.Row" })), StringComparison.Ordinal);
        Assert.Contains("ExtendedItem", File.ReadAllText(Source), StringComparison.Ordinal);
    }

    /// <summary>A value that starts with "-" would be read as an option, so a preview could write files.</summary>
    [Theory]
    [InlineData("migrate_convert_preview", "models", "--apply")]
    [InlineData("migrate_convert_preview", "file", "--apply")]
    [InlineData("migrate_scan", "folder", "--json")]
    [InlineData("migrate_convert_apply", "models", "")]
    public async Task Values_ThatLookLikeOptions_AreRefused(string tool, string name, string value)
    {
        await using var session = await Session.StartAsync(Root, false, true);
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));

        var (text, isError) = await session.CallAsync(tool, (name, name == "models" ? new[] { "N.Row", value } : value));

        Assert.True(isError);
        Assert.StartsWith("The call is refused.", text, StringComparison.Ordinal);
        Assert.Equal(Code, File.ReadAllText(Source));
    }

    /// <summary>Without names the command would take the next batch.</summary>
    [Fact]
    public async Task Apply_NeedsNames()
    {
        await using var session = await Session.StartAsync(Root, false, true);
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));

        var (_, isError) = await session.CallAsync("migrate_convert_apply", ("models", Array.Empty<string>()));

        Assert.True(isError);
        Assert.Equal(Code, File.ReadAllText(Source));
    }

    /// <summary>Paths outside the root are refused, also a neighbour with the same start and paths in the mapping file.</summary>
    [Theory]
    [InlineData("..")]
    [InlineData("../repo-old")]
    [InlineData("src/../../repo-old")]
    public async Task Paths_OutsideTheRoot_AreRefused(string folder)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "repo-old"));
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_scan", ("folder", folder));

        Assert.True(isError);
        Assert.Contains("is outside the folder", text, StringComparison.Ordinal);
    }

    /// <summary>A mapping file can name code anywhere.</summary>
    [Fact]
    public async Task MappingFile_WithASourceOutside_IsRefused()
    {
        var outside = Path.Combine(_folder, "other");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "Models.cs"), Code);
        new MappingFile("../other", "templates.json", [new MappedModel { Model = "N.Row", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/sitecore/templates/Row" }])
            .Save(Path.Combine(Root, MappingFile.DefaultName));
        await using var session = await Session.StartAsync(Root, false, true);

        var (text, isError) = await session.CallAsync("migrate_convert_apply", ("models", new[] { "N.Row" }));

        Assert.True(isError);
        Assert.Contains("is outside the folder", text, StringComparison.Ordinal);
        Assert.Equal(Code, File.ReadAllText(Path.Combine(outside, "Models.cs")));
    }

    /// <summary>A link inside the root can lead outside of it.</summary>
    [Fact]
    public async Task LinkThatLeadsOutside_IsRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Creating a link needs a right that a test run often does not have.
        }

        Directory.CreateDirectory(Path.Combine(_folder, "other"));
        Directory.CreateSymbolicLink(Path.Combine(Root, "link"), Path.Combine(_folder, "other"));
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_scan", ("folder", "link"));

        Assert.True(isError);
        Assert.Contains("is outside the folder", text, StringComparison.Ordinal);
    }

    /// <summary>The target of a link can go through another link that leads outside.</summary>
    [Fact]
    public async Task LinkThroughAnotherLink_IsRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(_folder, "out", "sub"));
        Directory.CreateSymbolicLink(Path.Combine(Root, "lk"), Path.Combine("..", "out"));
        Directory.CreateSymbolicLink(Path.Combine(Root, "l1"), Path.Combine("lk", "sub"));
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_scan", ("folder", "l1"));

        Assert.True(isError);
        Assert.Contains("is outside the folder", text, StringComparison.Ordinal);
    }

    /// <summary>Links that lead to each other refuse the call, and the server goes on.</summary>
    [Fact]
    public async Task LinksInACircle_AreRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateSymbolicLink(Path.Combine(Root, "a"), Path.Combine("b", "x"));
        Directory.CreateSymbolicLink(Path.Combine(Root, "b"), Path.Combine("a", "y"));
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_scan", ("folder", "a"));

        Assert.True(isError);
        Assert.Contains("goes through more than 40 links", text, StringComparison.Ordinal);
        Assert.False((await session.CallAsync("migrate_scan", ("folder", "src"))).IsError);
    }

    /// <summary>A linked file in the folder can be a file of another project.</summary>
    [Fact]
    public async Task LinkedFile_IsNotConverted()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var outside = Path.Combine(_folder, "Row.cs");
        File.Move(Source, outside);
        File.CreateSymbolicLink(Source, outside);
        File.WriteAllText(Path.Combine(Root, "src", "Other.cs"), Code.Replace("class Row", "class Other", StringComparison.Ordinal));
        await using var session = await Session.StartAsync(Root, apply: true);
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));

        var (text, _) = await session.CallAsync("migrate_convert_apply", ("models", new[] { "N.Row" }));

        Assert.DoesNotContain("Converted: 1", text, StringComparison.Ordinal);
        Assert.Equal(Code, File.ReadAllText(outside));
    }

    /// <summary>A catalog holds no templates of a linked file or folder.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkedItems_AreNotInTheCatalog(bool folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var outside = Path.Combine(_folder, "outside");
        SampleItems.Write(outside, ".yml", SampleItems.Unicorn);
        var items = Directory.CreateDirectory(Path.Combine(Root, "items")).FullName;
        if (folder)
        {
            Directory.CreateSymbolicLink(Path.Combine(items, "folder"), outside);
        }
        else
        {
            File.CreateSymbolicLink(Path.Combine(items, "file.yml"), Directory.GetFiles(outside, "Banner.yml", SearchOption.AllDirectories).Single());
        }

        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_catalog", ("folder", "items"), ("output", "items.json"));

        Assert.True(isError);
        Assert.False(File.Exists(Path.Combine(Root, "items.json")), text);
    }

    /// <summary>A call without a value that the tool needs says which one.</summary>
    [Fact]
    public async Task MissingValue_IsNamed()
    {
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_scan");

        Assert.True(isError);
        Assert.Contains("It needs a value for 'folder'", text, StringComparison.Ordinal);
    }

    /// <summary>A finding of 'check' is a result. A command that cannot run is an error.</summary>
    [Fact]
    public async Task Check_FindingsAreNotAnError()
    {
        await using var session = await Session.StartAsync(Root);
        var (missing, missingIsError) = await session.CallAsync("migrate_check");
        File.WriteAllText(Source, "using Axlis.ORM.Core; using Axlis.ORM.Attributes; namespace N { "
            + "[SitecoreTemplate(\"00000000-0000-0000-0000-000000000001\")] public class Row : ExtendedItem { public string Gone { get; set; } "
            + "public string A => GetField<TextField>(\"Gone\"); } }");
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));

        var (text, isError) = await session.CallAsync("migrate_check");

        Assert.True(missingIsError);
        Assert.Contains("does not exist", missing, StringComparison.Ordinal);
        Assert.False(isError);
        Assert.Contains("Errors: 1", text, StringComparison.Ordinal);
    }

    /// <summary>Differences are a result. The files have to be inside the root.</summary>
    [Fact]
    public async Task Compare_ReportsDifferences()
    {
        const string Snapshot = """
            {"schemaVersion":1,"database":"web","language":"en","site":"website","models":[{"model":"N.Row","items":[
              {"id":"1","path":"/a","properties":{"Title":{"value":"Hello"}}}]}]}
            """;
        File.WriteAllText(Path.Combine(Root, "before.json"), Snapshot);
        File.WriteAllText(Path.Combine(Root, "after.json"), Snapshot.Replace("Hello", "Bye", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(_folder, "outside.json"), Snapshot);
        await using var session = await Session.StartAsync(Root);

        var (text, isError) = await session.CallAsync("migrate_compare", ("before", "before.json"), ("after", "after.json"));
        var (_, isRefused) = await session.CallAsync("migrate_compare", ("before", "before.json"), ("after", "../outside.json"));

        Assert.False(isError);
        Assert.Contains("N.Row.Title: 1", text, StringComparison.Ordinal);
        Assert.True(isRefused);
    }

    /// <summary>The parts of a long report give the whole report.</summary>
    [Fact]
    public async Task LongReport_ComesInParts()
    {
        var classes = string.Concat(Enumerable.Range(0, 500).Select(number =>
            $"[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType] public class Row{number} {{ public virtual string Title {{ get; set; }} }}\n"));
        File.WriteAllText(Source, classes);
        await using var session = await Session.StartAsync(Root);
        await session.TextAsync("migrate_map", ("folder", "src"), ("catalog", "templates.json"));
        using var output = new StringWriter();
        using var error = new StringWriter();
        CommandLine.Run(["migrate", "plan", "--size", "1", "--file", Path.Combine(Root, MappingFile.DefaultName)], output, error);

        var whole = new List<string>();
        for (var start = 1; start > 0;)
        {
            var text = await session.TextAsync("migrate_plan", ("size", 1), ("startLine", start));
            var lines = text.TrimEnd('\n').Split('\n');
            Assert.True(lines.Length <= OutputPart.MaxLines + 1);
            whole.AddRange(lines[..^1]);
            var next = System.Text.RegularExpressions.Regex.Match(lines[^1], @"startLine (\d+)");
            start = next.Success ? int.Parse(next.Groups[1].Value) : 0;
        }

        Assert.Equal(output.ToString().ReplaceLineEndings("\n").TrimEnd('\n'), string.Join('\n', whole));
    }

    /// <summary>A line that is too long for a part is cut, and the next part goes on after it.</summary>
    [Fact]
    public void LongLine_IsCut()
    {
        var text = new string('a', OutputPart.MaxCharacters + 10) + "\nnext\n";

        var first = OutputPart.Take(text, 1, true);

        Assert.Contains("Line 1 is too long and is cut.", first, StringComparison.Ordinal);
        Assert.Contains("startLine 2", first, StringComparison.Ordinal);
        Assert.True(first.Length < OutputPart.MaxCharacters + 200);
        Assert.StartsWith("next\n", OutputPart.Take(text, 2, true), StringComparison.Ordinal);
    }

    /// <summary>The built program starts, lists its tools, writes only protocol messages and ends with its input.</summary>
    [Fact]
    public async Task Program_SpeaksTheProtocolOnly()
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Root,
        };
        start.ArgumentList.Add(typeof(MigrationServer).Assembly.Location);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync(limit.Token);
        foreach (var message in new[]
        {
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
        })
        {
            await process.StandardInput.WriteLineAsync(message.AsMemory(), limit.Token);
        }

        var lines = new List<string>();
        while (lines.Count < 2)
        {
            var line = await process.StandardOutput.ReadLineAsync(limit.Token);
            // The error output ends with the program, so it is only read when the program ended too early.
            if (line == null)
            {
                Assert.Fail(await errors);
            }

            lines.Add(line);
        }

        process.StandardInput.Close();
        lines.AddRange((await process.StandardOutput.ReadToEndAsync(limit.Token)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        await process.WaitForExitAsync(limit.Token);
        await errors;

        Assert.Equal(0, process.ExitCode);
        Assert.All(lines, line => Assert.Equal("2.0", JsonDocument.Parse(line).RootElement.GetProperty("jsonrpc").GetString()));
        Assert.Contains(lines, line => line.Contains("migrate_scan", StringComparison.Ordinal));
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // A server and a client that are connected in this process.
    private sealed class Session : IAsyncDisposable
    {
        private readonly McpServer _server;
        private readonly Task _run;
        private readonly CancellationTokenSource _stop = new();

        private Session(McpServer server, McpClient client)
        {
            (_server, Client) = (server, client);
            _run = server.RunAsync(_stop.Token);
        }

        public McpClient Client { get; private set; }

        public static async Task<Session> StartAsync(string root, bool decisions = false, bool apply = false)
        {
            var (toServer, toClient) = (new Pipe(), new Pipe());
            var server = McpServer.Create(
                new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()),
                MigrationServer.CreateOptions(root, decisions, apply));
            var session = new Session(server, null!);
            session.Client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
            return session;
        }

        public async Task<(string Text, bool IsError)> CallAsync(string tool, params (string Name, object Value)[] arguments)
        {
            var result = await Client.CallToolAsync(tool, arguments.ToDictionary(argument => argument.Name, argument => (object?)argument.Value));
            return (((TextContentBlock)Assert.Single(result.Content)).Text, result.IsError == true);
        }

        public async Task<string> TextAsync(string tool, params (string Name, object Value)[] arguments)
        {
            var (text, isError) = await CallAsync(tool, arguments);
            Assert.False(isError, text);
            return text;
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _stop.CancelAsync();
            try
            {
                await _run;
            }
            catch (OperationCanceledException)
            {
            }

            await _server.DisposeAsync();
            _stop.Dispose();
        }
    }
}
