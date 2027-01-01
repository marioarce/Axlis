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

    /// <summary>The class that a project has for an interface is its model, and no second one is written.</summary>
    [Theory]
    [InlineData("CallToAction")]
    [InlineData("ActionCard")]
    public void OneClass_IsTheModel(string name)
    {
        WriteModels("IStyle Style { get; set; }", Card(name));
        var mapping = Map();

        var entry = Assert.Single(mapping.Models, model => model.Model == $"N.{name}");
        Assert.Contains("It is the class of 'N.ICallToAction'.", entry.Reason);
        Assert.DoesNotContain(mapping.Models, model => model.Model == "N.ICallToAction");
        var report = CodeScanner.ScanFolder(_folder);
        Assert.Contains($"N.{name}", MigrationPlanner.CreatePlan(report, mapping).Batches.SelectMany(batch => batch.Models).Select(model => model.Model));
        Assert.Empty(MigrationPlanner.CreatePlan(report, mapping).Difference.NotInFile);

        var result = Convert(mapping, $"N.{name}", "N.ICallToAction", "N.Page");
        result.Save(_folder);

        Assert.DoesNotContain(result.Files, file => file.IsNew);
        Assert.Contains($"AsItem<{name}>()", Read("Models.cs"));
        AssertCompiles();
    }

    /// <summary>With several classes, the one with the name of the interface is its model.</summary>
    [Fact]
    public void SeveralClasses_TheOneWithTheName_IsTheModel()
    {
        WriteModels("IStyle Style { get; set; }", Card("CallToAction") + Card("ActionCard"));

        var models = Map().Models.Select(model => model.Model).ToList();

        Assert.Contains("N.CallToAction", models);
        Assert.DoesNotContain("N.ActionCard", models);
        Assert.DoesNotContain("N.ICallToAction", models);
    }

    /// <summary>With several classes and no name that fits, a person names one, and no class is written.</summary>
    [Fact]
    public void SeveralClasses_AreListed_AndAPersonNamesOne()
    {
        WriteModels("IStyle Style { get; set; }", Card("TextCard") + Card("ActionCard"));
        var mapping = Map();

        var entry = Assert.Single(mapping.Models, model => model.Model == "N.ICallToAction");
        Assert.Contains("Several classes implement it: N.ActionCard, N.TextCard.", entry.Reason);
        var result = Convert(mapping, "N.ICallToAction");
        Assert.Empty(result.Files);
        Assert.Contains("N.ActionCard, N.TextCard", Assert.Single(Assert.Single(result.Models).Reasons).Text);

        var chosen = new MappingFile("src", "templates.json", mapping.Models, implementations: [new ChosenClass("N.ICallToAction", "N.TextCard")]);
        var report = CodeScanner.ScanFolder(_folder, ["N.TextCard"]);
        var next = ModelMapper.Map(report, _catalog, chosen.Models, chosen.Implementations).Models.Select(model => model.Model).ToList();
        Assert.Contains("N.TextCard", next);
        Assert.DoesNotContain("N.ICallToAction", next);
        result = Convert(chosen, "N.Page");
        Assert.Contains("GlassBridge.Read<ICallToAction>", Assert.Single(result.Files).After);
    }

    /// <summary>A class that Axlis cannot create is not taken, and its name is not used a second time.</summary>
    [Theory]
    [InlineData("public CallToAction(int id) { }", "", "Axlis cannot create it")]
    [InlineData("", "abstract ", "Axlis cannot create it")]
    public void ClassThatCannotBeCreated_IsNamed(string constructor, string modifier, string reason)
    {
        WriteModels("IStyle Style { get; set; }", Card("CallToAction", constructor, modifier));

        var result = Convert(Map(), "N.ICallToAction");

        Assert.Contains(reason, Assert.Single(Assert.Single(result.Models).Reasons).Text);
        Assert.Empty(result.Files);
    }

    /// <summary>A class of a derived interface is not the class of the base interface.</summary>
    [Fact]
    public void ClassOfADerivedInterface_IsItsModelOnly()
    {
        WriteModels("IStyle Style { get; set; }", Card("ActionCard"), pageMembers: "public virtual IBaseLink Links { get; set; } public virtual ICallToAction Action { get; set; }");

        var mapping = Map();

        Assert.Contains("'N.ICallToAction'", mapping.Models.Single(model => model.Model == "N.ActionCard").Reason);
        Convert(mapping, "N.ActionCard", "N.Page").Save(_folder);
        Assert.Contains("AsItem<ActionCard>()", Read("Models.cs"));
        Assert.Contains("GlassBridge.Read<IBaseLink>", Read("Models.cs"));
    }

    /// <summary>A decision about the interface from an earlier run goes to its class.</summary>
    [Theory]
    [InlineData(MappingState.Confirmed)]
    [InlineData(MappingState.Skipped)]
    public void EarlierDecision_GoesToTheClass(MappingState state)
    {
        WriteModels("IStyle Style { get; set; }", Card("ActionCard"));
        var earlier = new MappedModel
        {
            Model = "N.ICallToAction",
            State = state,
            TemplateId = state == MappingState.Skipped ? null : Id(2),
            Template = state == MappingState.Skipped ? null : "/sitecore/templates/Project/Sample/CallToAction",
        };

        var models = ModelMapper.Map(CodeScanner.ScanFolder(_folder, ["N.ICallToAction"]), _catalog, [earlier]).Models;

        Assert.Equal(state, models.Single(model => model.Model == "N.ActionCard").State);
        Assert.DoesNotContain(models, model => model.Model == "N.ICallToAction");
    }

    /// <summary>A named class in the namespace of its interface goes next to it, not where most files are.</summary>
    [Fact]
    public void ChosenClass_OfTheSameNamespace_GoesNextToTheInterface()
    {
        WriteModels("IStyle Style { get; set; }");
        Directory.CreateDirectory(Path.Combine(_folder, "Other"));
        File.WriteAllText(Path.Combine(_folder, "Other", "A.cs"), "namespace N { public class A { } }");
        File.WriteAllText(Path.Combine(_folder, "Other", "B.cs"), "namespace N { public class B { } }");
        var mapping = With(Map(), implementations: [new ChosenClass("N.IStyle", "N.Look")], template: 1);

        var result = Convert(mapping, "N.IStyle");

        Assert.Equal("Look.cs", Assert.Single(result.Files).File);
    }

    /// <summary>
    /// A list on a field type that Axlis.ORM does not know stays with Glass Mapper. A known type that does not fit
    /// blocks the class.
    /// </summary>
    [Theory]
    [InlineData("Project Link List", ConversionState.Converted)]
    [InlineData("Droplink", ConversionState.Blocked)]
    public void List_OnAnUnknownFieldType_StaysWithGlassMapper(string fieldType, ConversionState state)
    {
        WriteModels("IStyle Style { get; set; }", pageMembers: "public virtual IEnumerable<ICallToAction> Links { get; set; }");
        Convert(Map(), "N.ICallToAction").Save(_folder);
        var catalog = new TemplateCatalog([.. _catalog.Templates.Where(template => template.Id != Id(3)), Template(3, "Page", fields: Typed(106, "Links", fieldType))]);

        var result = ModelConverter.Convert(_folder, Map(), catalog, ["N.Page"]);
        result.Save(_folder);

        var model = Assert.Single(result.Models);
        Assert.Equal(state, model.State);
        if (state == ConversionState.Converted)
        {
            Assert.Contains("GlassBridge.Read<IEnumerable<ICallToAction>>", Read("Models.cs"));
            Assert.Contains(model.Notes, note => note.Text.Contains($"'{fieldType}'", StringComparison.Ordinal));
        }
    }

    /// <summary>A class in another namespace finds the types that its interfaces write.</summary>
    [Theory]
    [InlineData("Size", "using Site.Models.Interfaces;")]
    [InlineData("Models.Size", "")]
    [InlineData("List<Size[]>", "using System.Collections.Generic;")]
    [InlineData("Size?", "")]
    public void ClassInAnotherNamespace_FindsTheTypes(string written, string usings)
    {
        WriteCard($"{written} Size {{ get; set; }}", usings);

        var text = ConvertCard();

        Assert.Contains("namespace Other", text);
        AssertCompiles();
    }

    /// <summary>Two types of the same name, which two interfaces of the chain use, stay apart.</summary>
    [Theory]
    [InlineData("Other", "Site.Models.Size Wide")]
    [InlineData("Site.Models.Interfaces", "Elsewhere.Size Narrow")]
    public void TwoTypesWithOneName_StayApart(string space, string line)
    {
        WriteCard("Size Wide { get; set; }", "", baseMembers: "Size Narrow { get; set; }", baseUsings: "using Elsewhere;");

        var text = ConvertCard(space);

        // The type that the new file would not find by its short name has its full name.
        Assert.Contains(line, text);
        AssertCompiles();
    }

    /// <summary>A type that the folder does not have, written with a part of its namespace, has no full name.</summary>
    [Fact]
    public void UnknownQualifiedType_Blocks()
    {
        WriteCard("Vendor.Thing Value { get; set; }", "");
        var mapping = CardMapping("Other");

        var result = Convert(mapping, "Site.Models.Interfaces.ICard");

        var model = Assert.Single(result.Models);
        Assert.Equal(ConversionState.Blocked, model.State);
        Assert.Contains("'Vendor.Thing'", Assert.Single(model.Reasons).Text);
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
        MappingFile file, IEnumerable<BaseClassMapping>? baseClasses = null, IEnumerable<ChosenClass>? implementations = null, int template = 4)
        => new(file.Source, file.Catalog, ModelsOf(file, implementations, template), baseClasses, implementations);

    // As 'map' would do with this choice.
    private static IEnumerable<MappedModel> ModelsOf(MappingFile file, IEnumerable<ChosenClass>? implementations, int template)
        => implementations == null ? file.Models : file.Models.Where(model => implementations.All(choice => choice.Interface != model.Model)).Concat(
            implementations.Select(choice => new MappedModel
            {
                Model = choice.Interface, State = MappingState.Confirmed, TemplateId = Id(template), Template = "/sitecore/templates/Project/Sample/BaseLink",
            }));

    private void WriteCard(string members, string usings, string baseMembers = "", string baseUsings = "")
    {
        File.WriteAllText(Path.Combine(_folder, "Sizes.cs"), """
            namespace Site.Models { public enum Size { Small } }
            namespace Elsewhere { public enum Size { Large } }
            """);
        File.WriteAllText(Path.Combine(_folder, "Base.cs"), $$"""
            {{baseUsings}}

            namespace Site.Base
            {
                public interface ICardBase
                {
                    {{baseMembers}}
                }
            }
            """);
        File.WriteAllText(Path.Combine(_folder, "ICard.cs"), Usings + $$"""
            {{usings}}

            namespace Site.Models.Interfaces
            {
                [SitecoreType(TemplateId = "{{Id(1)}}")]
                public interface ICard : Site.Base.ICardBase
                {
                    {{members}}
                }
            }
            """);
    }

    private MappingFile CardMapping(string space)
        => new("src", "templates.json",
            [new MappedModel { Model = "Site.Models.Interfaces.ICard", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/sitecore/templates/Project/Sample/Style" }],
            implementations: [new ChosenClass("Site.Models.Interfaces.ICard", $"{space}.Card")]);

    private string ConvertCard(string space = "Other")
    {
        var result = Convert(CardMapping(space), "Site.Models.Interfaces.ICard");
        result.Save(_folder);
        var model = Assert.Single(result.Models);
        Assert.True(model.State == ConversionState.Converted, string.Join(" ", model.Reasons.Select(reason => reason.Text)));
        return File.ReadAllText(Path.Combine(_folder, Assert.Single(result.Files).File));
    }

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

    private static string Card(string name, string constructor = "", string modifier = "")
        => $"public {modifier}class {name} : ICallToAction {{ {constructor} public virtual string Label {{ get; set; }} public virtual IStyle Style {{ get; set; }} public virtual string Target {{ get; set; }} }}\n";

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
