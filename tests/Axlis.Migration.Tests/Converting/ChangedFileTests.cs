using System.Text.RegularExpressions;
using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Tests for the new text of a file and its diff.</summary>
public sealed class ChangedFileTests : IDisposable
{
    private const string Class = "[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType(TemplateId = \"00000000-0000-0000-0000-000000000001\")]\n"
        + "public class Row\n{\n    public virtual string Title { get; set; }\n}\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-file-").FullName;

    /// <summary>A long file with changes far apart gives a small diff at a small cost.</summary>
    [Fact]
    public void LongFile_HasASmallDiff()
    {
        var methods = string.Concat(Enumerable.Range(0, 50_000).Select(number => $"    public int M{number}() => {number};\n"));
        var file = Convert("public class Other { }\n" + Class.Replace("{ get; set; }\n", "{ get; set; }\n" + methods + "    public virtual string Text { get; set; }\n"));

        var diff = file.GetDiff();

        Assert.Equal(file.After, Patch(file.Before, diff));
        Assert.True(diff.Split('\n').Length < 60);
    }

    /// <summary>The diff turns the old text into the new one.</summary>
    [Theory]
    [InlineData("using Glass.Mapper.Sc.Configuration.Attributes;\n\nnamespace N\n{\n" + Class + "}\n")]
    [InlineData(Class)]
    [InlineData("// License\n" + Class)]
    public void Diff_GivesTheNewText(string code)
    {
        var file = Convert(code);

        Assert.Equal(file.After, Patch(file.Before, file.GetDiff()));
    }

    /// <summary>A file that does not end with a new line says so in its diff, as 'patch' expects.</summary>
    [Fact]
    public void Diff_MarksAMissingNewLineAtTheEnd()
    {
        var file = Convert(Class.TrimEnd('\n'));

        var diff = file.GetDiff();

        Assert.EndsWith(" }\n\\ No newline at end of file\n", diff, StringComparison.Ordinal);
        Assert.Equal(file.After, Patch(file.Before, diff));
    }

    /// <summary>New imports go where the compiler allows them, and where every build sees them.</summary>
    [Theory]
    [InlineData("[assembly: System.CLSCompliant(false)]\nnamespace N\n{\n" + Class + "}\n")]
    [InlineData("[assembly: System.CLSCompliant(false)]\n\n" + Class)]
    [InlineData("#if !NET48\nusing System;\n#endif\n\nnamespace N\n{\n" + Class + "}\n")]
    [InlineData("using System.Text;\n#if !NET48\nusing System;\n#endif\n\nnamespace N\n{\n" + Class + "}\n")]
    [InlineData("#if !NET48\nusing System;\n#endif\n// Models\n" + Class)]
    [InlineData("#if !NET48\n[assembly: System.CLSCompliant(false)]\n#endif\n\nnamespace N\n{\n" + Class + "}\n")]
    [InlineData("#define FAST\n\n" + Class)]
    [InlineData("// License\n#define FAST\n#undef SLOW\n// A row.\n" + Class)]
    [InlineData("#if !NET48\n#define FAST\n#endif\n" + Class)]
    public void Imports_AreWhereTheyWork(string code)
    {
        var file = Convert(code);

        foreach (var symbols in new[] { Array.Empty<string>(), ["NET48"] })
        {
            Assert.Empty(Errors(file.After, symbols));
        }
    }

    /// <summary>'extern alias' stays in front of the new imports.</summary>
    [Fact]
    public void Imports_ComeAfterExternAlias()
    {
        var file = Convert("extern alias Other;\n\n// A row.\n" + Class);

        Assert.StartsWith("extern alias Other;\nusing Axlis.ORM", file.After, StringComparison.Ordinal);
        Assert.Contains("// A row.\n[", file.After, StringComparison.Ordinal);
    }

    /// <summary>A comment that would be lost blocks the class.</summary>
    [Theory]
    [InlineData("[SitecoreType( // the template\n TemplateId = \"00000000-0000-0000-0000-000000000001\")] public class Row { public virtual string Title { get; set; } }")]
    [InlineData("[SitecoreType(TemplateId = \"00000000-0000-0000-0000-000000000001\")] public class Row { [SitecoreField(/* why */ \"Title\")] public virtual string Title { get; set; } }")]
    [InlineData("[SitecoreType(TemplateId = \"00000000-0000-0000-0000-000000000001\"), /* and */ System.Serializable] public class Row { }")]
    [InlineData("[SitecoreType(TemplateId = \"00000000-0000-0000-0000-000000000001\")] public class Row { [SitecoreInfo(SitecoreInfoType.Name)] // key\n public virtual string Name { get; } }")]
    public void CommentInBrackets_Blocks(string code)
    {
        File.WriteAllText(Path.Combine(_folder, "Models.cs"), "using Glass.Mapper.Sc.Configuration; using Glass.Mapper.Sc.Configuration.Attributes;\n" + code);

        var result = ModelConverter.Convert(_folder, Map(), Catalog(), ["Row"]);

        var model = Assert.Single(result.Models);
        Assert.Contains(model.Reasons, reason => reason.Text.Contains("comment", StringComparison.Ordinal));
        Assert.Empty(result.Files);
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static TemplateCatalog Catalog()
        => new([Template(1, "Row", fields: [Field(101, "Title"), Field(102, "Text")])]);

    private MappingFile Map()
        => new("src", "templates.json", ModelMapper.Map(CodeScanner.ScanFolder(_folder), Catalog(), []).Models);

    private ConvertedFile Convert(string code)
    {
        File.WriteAllText(Path.Combine(_folder, "Models.cs"), code);
        var mapping = Map();
        var names = mapping.Models.Where(model => model.Model.EndsWith("Row", StringComparison.Ordinal)).Select(model => model.Model);
        var result = ModelConverter.Convert(_folder, mapping, Catalog(), names);
        Assert.All(result.Models, model => Assert.True(
            model.State == ConversionState.Converted, string.Join(" ", model.Reasons.Select(reason => reason.Text))));
        return Assert.Single(result.Files);
    }

    private static List<string> Errors(string code, string[] symbols)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(Axlis.ORM.Core.ExtendedItem).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp10, preprocessorSymbols: symbols));
        return CSharpCompilation.Create("c", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .GetDiagnostics()
            .Where(found => found.Severity == DiagnosticSeverity.Error)
            .Select(found => found.ToString())
            .ToList();
    }

    // Applies a unified diff, and checks the lines that it expects to find.
    private static string Patch(string text, string diff)
    {
        var old = text.Split('\n');
        var result = new List<string>();
        var next = 0;
        foreach (var line in diff.Split('\n').Skip(2).SkipLast(1).Where(line => !line.StartsWith('\\')))
        {
            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                var start = int.Parse(Regex.Match(line, @"-(\d+)").Groups[1].Value) - 1;
                result.AddRange(old[next..start]);
                next = start;
                continue;
            }

            if (line[0] != '+')
            {
                Assert.Equal(line[1..], old[next++]);
            }

            if (line[0] != '-')
            {
                result.Add(line[1..]);
            }
        }

        result.AddRange(old[next..]);
        return string.Join('\n', result);
    }
}
