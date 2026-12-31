using System.Text.RegularExpressions;
using Axlis.Cli;
using Axlis.Mcp;

namespace Axlis.Migration.Tests.Mcp;

/// <summary>Tests that the migration Skill cannot get out of date unseen.</summary>
public sealed class MigrationSkillTests
{
    private static readonly string Folder = Path.Combine(RepositoryRoot(), "skills", "axlis-migration");

    private static string Skill => File.ReadAllText(Path.Combine(Folder, "SKILL.md"));

    private static string AllText => string.Join('\n', Directory.GetFiles(Folder, "*.md", SearchOption.AllDirectories).Select(File.ReadAllText));

    /// <summary>The front matter follows the Agent Skills format.</summary>
    [Fact]
    public void FrontMatter_IsValid()
    {
        var lines = Skill.ReplaceLineEndings("\n").Split('\n');
        Assert.Equal("---", lines[0]);
        var values = lines.Skip(1).TakeWhile(line => line != "---")
            .Select(line => line.Split(": ", 2))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

        Assert.Equal(Path.GetFileName(Folder), values["name"]);
        Assert.InRange(values["description"].Length, 1, 1024);
        Assert.InRange(values["compatibility"].Length, 1, 500);
        Assert.InRange(lines.Length, 1, 499);
    }

    /// <summary>Each link to a file of the Skill leads to a file.</summary>
    [Fact]
    public void Links_LeadToFiles()
    {
        var links = Regex.Matches(Skill, @"\]\((?!https:)([^)#]+)\)").Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(links);
        Assert.All(links, link => Assert.True(File.Exists(Path.Combine(Folder, link)), link));
    }

    /// <summary>Every command that the Skill names exists, and it names all of them.</summary>
    [Fact]
    public void Commands_AreThoseOfTheCommandLine()
    {
        var help = Help();
        var known = Regex.Matches(help, @"^\s+axlis migrate (\w+(?: (?:confirm|skip))?)", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .Order(StringComparer.Ordinal);

        var named = Regex.Matches(AllText, @"axlis migrate (\w+(?: (?:confirm|skip))?)")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(known, named);
    }

    /// <summary>Every option that the Skill names is one of the command line.</summary>
    [Fact]
    public void Options_AreThoseOfTheCommandLine()
    {
        var known = Options(Help());
        var named = Options(AllText);

        Assert.NotEmpty(named);
        Assert.Empty(named.Except(known));
    }

    /// <summary>Every tool that the Skill names is one of the server, and it names all of them.</summary>
    [Fact]
    public void Tools_AreThoseOfTheServer()
    {
        var known = MigrationServer.CreateOptions(Folder, allowDecisions: true, allowApply: true)
            .ToolCollection!.Select(tool => tool.ProtocolTool.Name)
            .Order(StringComparer.Ordinal);

        var named = Regex.Matches(AllText, @"\bmigrate_[a-z_]+")
            .Select(match => match.Value)
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(known, named);
    }

    private static HashSet<string> Options(string text)
        => Regex.Matches(text, @"(?<![\w-])--[a-z][a-z-]*").Select(match => match.Value).ToHashSet(StringComparer.Ordinal);

    private static string Help()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, CommandLine.Run(["--help"], output, error, CancellationToken.None));
        return output.ToString();
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Axlis.Migration.sln")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The tests run from a folder of the repository.");
    }
}
