using System.Text;
using Axlis.Migration.Catalog;
using Axlis.Migration.Checking;
using Axlis.Migration.Converting;
using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
using Axlis.Migration.Scanning;
using Axlis.ORM.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Classes that are written for interfaces without one.</summary>
public sealed class InterfaceClassTests : IDisposable
{
    private const string Usings = "using Glass.Mapper.Sc.Configuration.Attributes;\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-interface-").FullName;

    private readonly TemplateCatalog _catalog = new(
        [
            Template(1, "Style", fields: Field(101, "Css")),
            Template(2, "CallToAction", [Id(4)], Field(102, "Label"), Typed(103, "Style", "Droplink")),
            Template(3, "Page", fields: [Typed(105, "Action", "Droplink"), Typed(106, "Links", "Treelist")]),
            Template(4, "BaseLink", fields: Field(104, "Target")),
        ]);

    /// <summary>
    /// The class has the members of the interface and of its bases, the next classes use it in the same run, and the
    /// result compiles. A second run changes nothing.
    /// </summary>
    [Fact]
    public void Interface_GetsAClass()
    {
        WriteModels("IStyle Style { get; set; }");
        var mapping = Map();

        var result = Convert(mapping, "N.IStyle", "N.ICallToAction", "N.Page");
        result.Save(_folder);

        Assert.All(result.Models, model => Assert.True(
            model.State == ConversionState.Converted, model.Model + ": " + string.Join(" ", model.Reasons.Select(reason => reason.Text))));
        Assert.Equal(["N.ICallToAction", "N.IStyle", "N.Page"], result.Models.Select(model => model.Model));
        var action = Read("CallToAction.cs");
        Assert.Contains("[SitecoreTemplate(\"{00000000-0000-0000-0000-000000000002}\")]", action);
        Assert.Contains("public class CallToAction : ExtendedItem, ICallToAction", action);
        Assert.Contains("GetField<TextField>(\"Label\")", action);
        Assert.Contains("GetField<TextField>(\"Target\")", action);
        // The property hides the name of the class, so it is written in full.
        Assert.Contains("AsItem<N.Style>()", action);
        Assert.Contains("AsItem<CallToAction>()", Read("Models.cs"));
        Assert.Equal(Encoding.UTF8.GetPreamble(), File.ReadAllBytes(Path.Combine(_folder, "Style.cs"))[..3]);
        Assert.StartsWith("--- /dev/null\n+++ b/", result.Files.First(file => file.IsNew).GetDiff());
        AssertCompiles();

        // Before the next 'map', the entries of the interfaces are no work that waits, and no difference.
        var status = MigrationPlanner.GetStatus(CodeScanner.ScanFolder(_folder), mapping);
        Assert.Equal((0, 0), (status.Ready, status.Difference.Outdated.Count));
        Assert.Equal(3, status.Converted);
        Assert.Empty(MigrationPlanner.CreatePlan(CodeScanner.ScanFolder(_folder), mapping).Batches);
        Assert.Equal(3, ModelChecker.Check(_folder, mapping, _catalog).Classes);
        var again = Convert(mapping, "N.IStyle", "N.ICallToAction", "N.Page");
        Assert.Empty(again.Files);
        Assert.DoesNotContain(Map().Models, model => model.Model is "N.IStyle" or "N.ICallToAction");
    }

    /// <summary>A class that was converted before its value had a class is converted again.</summary>
    [Fact]
    public void Reader_ConvertedEarlier_IsNamed()
    {
        WriteModels("IStyle Style { get; set; }");
        var mapping = Map();
        Convert(mapping, "N.ICallToAction").Save(_folder);
        Assert.Contains("GlassBridge.Read<IStyle>", Read("CallToAction.cs"));

        var style = Convert(mapping, "N.IStyle");
        style.Save(_folder);

        Assert.Contains(Assert.Single(style.Models).Notes, note => note.Text.Contains("Convert 'N.CallToAction' again", StringComparison.Ordinal));
        Convert(mapping, "N.CallToAction").Save(_folder);
        Assert.Contains("AsItem<N.Style>()", Read("CallToAction.cs"));
    }

    /// <summary>The base class of the project is used when it has an interface below, and its members are left out.</summary>
    [Fact]
    public void BaseClass_OfTheProject_IsUsed()
    {
        WriteModels("IStyle Style { get; set; }");
        File.WriteAllText(Path.Combine(_folder, "ProjectItem.cs"), """
            using Axlis.ORM.Core;
            using Axlis.ORM.Core.FieldTypes;

            namespace N
            {
                public class OldBase { }

                public class ProjectItem : ExtendedItem, IBaseLink
                {
                    public virtual string Target => GetField<TextField>("Target");
                }
            }
            """);
        var mapping = With(Map(), baseClasses: [new BaseClassMapping("N.OldBase", "N.ProjectItem")]);

        var result = Convert(mapping, "N.ICallToAction");
        result.Save(_folder);

        Assert.Equal(ConversionState.Blocked, Assert.Single(result.Models).State);
        Assert.Contains("'Target'", Assert.Single(result.Models).Reasons[0].Text);
        var text = File.ReadAllText(Path.Combine(_folder, "ProjectItem.cs"));
        File.WriteAllText(Path.Combine(_folder, "ProjectItem.cs"), text.Replace("public virtual string Target => GetField<TextField>(\"Target\");", "public virtual string Target { get => GetField<TextField>(\"Target\"); set => SetOverride(value); }", StringComparison.Ordinal));

        result = Convert(mapping, "N.ICallToAction");
        result.Save(_folder);

        Assert.Equal(ConversionState.Converted, Assert.Single(result.Models).State);
        var action = Read("CallToAction.cs");
        Assert.Contains("class CallToAction : ProjectItem, ICallToAction", action);
        Assert.DoesNotContain(" Target", action);
        AssertCompiles();
    }

    /// <summary>A person can name the class, also for an interface that classes of derived interfaces implement.</summary>
    [Fact]
    public void ChosenClass_IsWritten()
    {
        WriteModels("IStyle Style { get; set; }", pageMembers: "public virtual IEnumerable<IBaseLink> Links { get; set; }");
        Convert(Map(), "N.ICallToAction").Save(_folder);
        var mapping = With(Map(), implementations: [new ChosenClass("N.IBaseLink", "Models.Link")]);
        Assert.Contains(mapping.Models, model => model.Model == "N.IBaseLink");

        var result = Convert(mapping, "N.IBaseLink", "N.Page");
        result.Save(_folder);

        Assert.All(result.Models, model => Assert.Equal(ConversionState.Converted, model.State));
        Assert.Contains("namespace Models", Read("Link.cs"));
        Assert.Contains("As<Models.Link>()", Read("Models.cs"));
        AssertCompiles();
    }

    /// <summary>A base interface that only classes of derived interfaces implement is left to Glass Mapper.</summary>
    [Fact]
    public void BaseInterface_OfAClass_IsLeftToGlassMapper()
    {
        WriteModels("IStyle Style { get; set; }", pageMembers: "public virtual IBaseLink Action { get; set; }");
        Convert(Map(), "N.ICallToAction").Save(_folder);
        var mapping = new MappingFile("src", "templates.json", Map().Models.Append(new MappedModel
        {
            Model = "N.IBaseLink", State = MappingState.Confirmed, TemplateId = Id(4), Template = "/sitecore/templates/Project/Sample/BaseLink",
        }));

        var result = Convert(mapping, "N.IBaseLink", "N.Page");
        result.Save(_folder);

        Assert.Equal(ConversionState.Skipped, result.Models.Single(model => model.Model == "N.IBaseLink").State);
        Assert.Contains("GlassBridge.Read<IBaseLink>", Read("Models.cs"));
    }

    /// <summary>What stops a class gives a reason, and nothing is written.</summary>
    [Theory]
    [InlineData("IStyle Style { get; set; } void Run();", "", "which is no property")]
    [InlineData("new int Target { get; set; }", "", "with other types")]
    [InlineData("IStyle Style { get; set; }", "public class CallToAction { }", "is taken")]
    public void Blocked_SaysWhy(string members, string more, string reason)
    {
        WriteModels(members, more);

        var result = Convert(Map(), "N.ICallToAction");

        var model = Assert.Single(result.Models);
        Assert.Equal(ConversionState.Blocked, model.State);
        Assert.Contains(model.Reasons, found => found.Text.Contains(reason, StringComparison.Ordinal));
        Assert.Empty(result.Files);
    }

    /// <summary>A file is never replaced, and a project that lists its files is named.</summary>
    [Fact]
    public void Files_AreNotReplaced_AndProjectsThatListThemAreNamed()
    {
        WriteModels("IStyle Style { get; set; }");
        File.WriteAllText(Path.Combine(_folder, "Site.csproj"), "<Project><ItemGroup><Compile Include=\"Models.cs\" /></ItemGroup></Project>");
        File.WriteAllText(Path.Combine(_folder, "style.CS.bak"), "");
        File.WriteAllText(Path.Combine(_folder, "CallToAction.cs"), "// kept");

        var result = Convert(Map(), "N.ICallToAction", "N.IStyle");

        Assert.Contains("there already", result.Models[0].Reasons[0].Text);
        Assert.Contains(result.Models[1].Notes, note => note.Text.Contains("Add 'Style.cs' to it", StringComparison.Ordinal));
    }

    /// <summary>Removes the folder.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static CatalogField Typed(int id, string name, string type) => new()
    {
        Id = Id(id),
        Name = name,
        Type = type,
        Section = "Content",
        Shared = false,
        Unversioned = false,
    };

    private static MappingFile With(
        MappingFile file, IEnumerable<BaseClassMapping>? baseClasses = null, IEnumerable<ChosenClass>? implementations = null)
        => new(file.Source, file.Catalog, ModelsOf(file, implementations), baseClasses, implementations);

    // As 'map' would do with this choice.
    private static IEnumerable<MappedModel> ModelsOf(MappingFile file, IEnumerable<ChosenClass>? implementations)
        => implementations == null ? file.Models : file.Models.Where(model => implementations.All(choice => choice.Interface != model.Model)).Concat(
            implementations.Select(choice => new MappedModel
            {
                Model = choice.Interface, State = MappingState.Confirmed, TemplateId = Id(4), Template = "/sitecore/templates/Project/Sample/BaseLink",
            }));

    private void WriteModels(string actionMembers, string more = "", string pageMembers = "public virtual ICallToAction Action { get; set; }")
        => File.WriteAllText(Path.Combine(_folder, "Models.cs"), Usings + $$"""
            using System.Collections.Generic;

            namespace N
            {
                [SitecoreType(TemplateId = "{{Id(4)}}")]
                public interface IBaseLink
                {
                    string Target { get; set; }
                }

                [SitecoreType(TemplateId = "{{Id(1)}}")]
                public interface IStyle
                {
                    string Css { get; set; }
                }

                [SitecoreType(TemplateId = "{{Id(2)}}")]
                public interface ICallToAction : IBaseLink
                {
                    string Label { get; set; }
                    {{actionMembers}}
                }

                [SitecoreType(TemplateId = "{{Id(3)}}")]
                public class Page
                {
                    {{pageMembers}}
                }

                {{more}}
            }
            """);

    private MappingFile Map()
    {
        var report = CodeScanner.ScanFolder(_folder);
        return new MappingFile("src", "templates.json", ModelMapper.Map(report, _catalog, []).Models);
    }

    private string Read(string file) => File.ReadAllText(Path.Combine(_folder, file));

    private ConversionResult Convert(MappingFile mapping, params string[] models)
        => ModelConverter.Convert(_folder, mapping, _catalog, models);

    // Glass Mapper is not there any more, so its using is left out.
    private void AssertCompiles()
    {
        var trees = Directory.GetFiles(_folder, "*.cs")
            .Select(path => CSharpSyntaxTree.ParseText(
                File.ReadAllText(path)
                    .Replace("using Glass.Mapper.Sc.Configuration.Attributes;", string.Empty, StringComparison.Ordinal)
                    .Replace("[SitecoreType", "//", StringComparison.Ordinal),
                new CSharpParseOptions(LanguageVersion.CSharp7_3)))
            // The migration tool does not reference the bridge, so a stand-in takes its place.
            .Append(CSharpSyntaxTree.ParseText(
                "namespace Axlis.ORM.Bridge.GlassMapper { public static class GlassBridge { public static T Read<T>(Axlis.ORM.Core.ExtendedItem model, string property = \"\") => default(T); } }",
                new CSharpParseOptions(LanguageVersion.CSharp7_3)));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(ExtendedItem).Assembly.Location)
            .Append(typeof(ORM.IExtendedItem).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        using var stream = new MemoryStream();
        var emitted = CSharpCompilation
            .Create("converted", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .Emit(stream);
        Assert.Empty(emitted.Diagnostics.Where(found => found.Severity == DiagnosticSeverity.Error).Select(found => found.ToString()));
    }
}
