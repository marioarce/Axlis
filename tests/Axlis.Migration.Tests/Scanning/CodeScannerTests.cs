using Axlis.Migration.Scanning;
using static Axlis.Migration.Scanning.ModelLibrary;

namespace Axlis.Migration.Tests.Scanning;

/// <summary>
/// Tests for <see cref="CodeScanner"/>. The folder <c>Sample</c> is a made-up project. It is copied to the output
/// as text and never compiled. The expected numbers below were counted by hand.
/// </summary>
public sealed class CodeScannerTests : IDisposable
{
    private static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "Scanning", "Sample");
    private static readonly ScanReport Report = CodeScanner.ScanFolder(Sample);

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-scan-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Models are found by library, and classes that are no models are left out.</summary>
    [Fact]
    public void Sample_HasTheModelsOfTheHandCount()
    {
        Assert.Equal(10, Report.Files);
        Assert.Equal(7, Report.Views);
        Assert.Equal(
            [
                ("SampleSite.Models.Articles.Article", Synthesis, false),
                ("SampleSite.Models.Articles.IArticleItem", Synthesis, true),
                ("SampleSite.Models.Banner", Glass, false),
                ("SampleSite.Models.CallToAction", Glass, false),
                ("SampleSite.Models.ContentBase", Glass, false),
                ("SampleSite.Models.Converted.Teaser", ModelLibrary.Axlis, false),
                ("SampleSite.Models.Footer", Glass, false),
                ("SampleSite.Models.Gallery", Glass, false),
                ("SampleSite.Models.Header", Glass, false),
                ("SampleSite.Models.ICard", Glass, true),
                ("SampleSite.Models.IHasTitle", Glass, true),
                ("SampleSite.Models.IPromo", Glass, true),
                ("SampleSite.Models.Quote", Glass, false),
            ],
            Report.Models.Select(model => (model.Name, model.Library, model.IsInterface)));
    }

    /// <summary>Types are counted for each library. A type that is not in the folder is marked.</summary>
    [Fact]
    public void Sample_HasThePropertyTypesOfTheHandCount()
        => Assert.Equal(
            [
                new(Glass, "string", 8, true),
                new(Glass, "ExternalValue", 1, false),
                new(Glass, "Glass.Mapper.Sc.Fields.Image", 1, true),
                new(Glass, "Glass.Mapper.Sc.Fields.Link", 1, true),
                new(Glass, "System.DateTime?", 1, true),
                new(Glass, "System.Guid", 1, true),
                new(Glass, "int", 1, true),
                new(Glass, "list of models", 1, true),
                new(Glass, "model", 1, true),
                new(Synthesis, "Synthesis.FieldTypes.Interfaces.ITextField", 2, true),
                new(ModelLibrary.Axlis, "string", 2, true),
            ],
            Report.PropertyTypes);

    /// <summary>Own logic is code that someone wrote, not generated code and not the reading of a field.</summary>
    [Fact]
    public void Sample_HasTheOwnLogicOfTheHandCount()
        => Assert.Equal(
            [
                "SampleSite.Models.Articles.Article: ShortHeading",
                "SampleSite.Models.Banner: HasLinks, GetHeading",
                "SampleSite.Models.Converted.Teaser: HasTitle",
            ],
            Report.Models
                .Where(model => model.OwnLogic.Count > 0)
                .Select(model => $"{model.Name}: {string.Join(", ", model.OwnLogic)}"));

    /// <summary>The place of a partial class is the part that someone wrote.</summary>
    [Fact]
    public void Sample_HasThePlacesOfTheModels()
    {
        CodeLocation Find(string name) => Report.Models.Single(model => model.Name.EndsWith(name, StringComparison.Ordinal)).Location;

        Assert.Equal(new CodeLocation("Models/Attributed.cs", 10), Find(".Banner"));
        Assert.Equal(new CodeLocation("Models/Article.Custom.cs", 3), Find(".Article"));
    }

    /// <summary>Calls are counted through properties, <c>?.</c>, extension methods and unknown arguments.</summary>
    [Fact]
    public void Sample_HasTheLibraryCallsOfTheHandCount()
        => Assert.Equal(
            [
                new(Glass, "IMvcContext.GetDataSourceItem", 2),
                new(Glass, "ISitecoreService.GetItem", 2),
                new(Glass, "IGlassHtml.Editable", 1),
                new(Glass, "ISitecoreService.GetItems", 1),
                new(Synthesis, "ItemExtensions.As", 1),
                new(Synthesis, "ItemExtensions.AsStronglyTypedCollectionOf", 1),
            ],
            Report.LibraryCalls);

    /// <summary>What the code does not show is listed with its place.</summary>
    [Fact]
    public void Sample_ListsUnclearCode()
        => Assert.Equal(
            [
                "Models/Conventions.cs:18 'PromoCopy' has the Glass Mapper model 'IPromo' as a base, but nothing shows that Glass Mapper uses 'PromoCopy' itself. It is not counted.",
                "Site/Broken.cs:7 The file has a syntax error, so parts of it may be missing from the counts.",
                "Site/ContentRepository.cs:26 'GetAll' passes 'TModel' to Glass Mapper, but no C# code in this folder shows which models it stands for.",
                "Site/ContentRepository.cs:33 'SiteSettings' is used as a Glass Mapper model, but this folder does not have its class.",
                "Site/Unclear.cs:4 'SitecoreType' may come from Glass Mapper, but this file does not show it. It is not counted.",
                "Site/Unclear.cs:11 'GetDataSourceItem' may come from Glass Mapper, but this file does not show it. It is not counted.",
                "Views/Plain/External.cshtml:1 'ExternalModel' is the model of a view, but this folder does not have its class, or the view does not show its namespace.",
                "Views/Plain/Search.cshtml:4 'SearchViewModel' is the model of a view, but nothing shows whether Glass Mapper or a controller creates it. It is not counted.",
            ],
            Report.Unclear.Select(entry => $"{entry.Location.File}:{entry.Location.Line} {entry.Reason}"));

    /// <summary>Global using directives, aliases and full names lead to the library too.</summary>
    [Fact]
    public void Names_AreResolvedLikeInTheCompiler()
    {
        Write("Usings.cs", "global using Glass.Mapper.Sc.Configuration.Attributes;");
        Write("Alias.cs", "using Map = Glass.Mapper.Sc.Configuration.Attributes.SitecoreTypeAttribute; [Map] public class A { }");
        Write("Global.cs", "[SitecoreType] public class B { }");
        Write("Full.cs", "[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType] public class C { }");

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Equal(["A", "B", "C"], report.Models.Select(model => model.Name));
        Assert.Empty(report.Unclear);
    }

    /// <summary>A class of the project with a name of the library is not the library class.</summary>
    [Fact]
    public void Names_OfTheProjectAreNotTakenForTheLibrary()
    {
        Write("Own.cs", """
            public class SitecoreTypeAttribute : System.Attribute { }
            [SitecoreType] public class A { }
            public class Store { public T GetDataSourceItem<T>() => default; }
            public class User { public void Run() => new Store().GetDataSourceItem<A>(); }
            """);

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Empty(report.Models);
        Assert.Empty(report.LibraryCalls);
        Assert.Empty(report.Unclear);
    }

    /// <summary>A generic class passes its type parameter on, also through its interface and a base class.</summary>
    [Fact]
    public void Models_AreFoundThroughGenericClasses()
    {
        Write("Generic.cs", """
            using Glass.Mapper.Sc;
            public class A { }
            public class B { }
            public interface IStore<T> { T Load(); }
            public abstract class StoreBase<T> where T : class
            {
                protected ISitecoreService Service;
                public T Load() => Service.GetItem<T>("/");
            }
            public class Store<TModel> : StoreBase<TModel>, IStore<TModel> where TModel : class { }
            public class Page { public Page(IStore<A> a) { new Store<B>().Load(); } }
            """);

        Assert.Equal(["A", "B"], CodeScanner.ScanFolder(_folder).Models.Select(model => model.Name));
    }

    /// <summary>A model of two libraries is not counted for one of them.</summary>
    [Fact]
    public void Model_OfTwoLibrariesIsMixed()
    {
        Write("Mixed.cs", """
            [Glass.Mapper.Sc.Configuration.Attributes.SitecoreType]
            public class A : Axlis.ORM.Core.ExtendedItem { }
            """);

        Assert.Equal(Mixed, Assert.Single(CodeScanner.ScanFolder(_folder).Models).Library);
    }

    /// <summary>Two projects can have a class with the same name.</summary>
    [Fact]
    public void Model_DeclaredTwiceIsUnclear()
    {
        const string code = "[Glass.Mapper.Sc.Configuration.Attributes.SitecoreType] public class A { public string Title { get; set; } }";
        Write("One/A.cs", code);
        Write("Two/A.cs", code);

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Single(report.Models);
        Assert.Equal([new PropertyTypeCount(Glass, "string", 1, true)], report.PropertyTypes);
        Assert.Contains("declared more than once", Assert.Single(report.Unclear).Reason, StringComparison.Ordinal);
    }

    /// <summary>A class inside another type may be a model or not. It must not disappear from the report.</summary>
    [Fact]
    public void Models_InsideOtherTypesAreUnclear()
    {
        Write("Wrapped.cs", """
            using System;
            using System.Collections.Generic;
            using Glass.Mapper.Sc;
            public class A { }
            public class B { }
            public class C { }
            public class Known { }
            [Glass.Mapper.Sc.Configuration.Attributes.SitecoreType]
            public class Page
            {
                public PagedList<A> Items { get; set; }
                public Lazy<List<B>> Lazy { get; set; }
                public Lazy<Known> LazyKnown { get; set; }
                public Known Known { get; set; }
            }
            public class Reader { public void Read(ISitecoreService service) => service.GetItem<Dictionary<string, C>>("/"); }
            """);

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Equal(["Known", "Page"], report.Models.Select(model => model.Name));
        Assert.Equal(
            [
                "11 'A' is used by Glass Mapper inside 'PagedList<A>', so it may be a model. It is not counted.",
                "12 'B' is used by Glass Mapper inside 'System.Lazy<System.Collections.Generic.List<B>>', so it may be a model. It is not counted.",
                "16 'C' is used by Glass Mapper inside 'System.Collections.Generic.Dictionary<string, C>', so it may be a model. It is not counted.",
            ],
            report.Unclear.Select(entry => $"{entry.Location.Line} {entry.Reason}"));
    }

    /// <summary>A view can have its own base class, from the project or from a package.</summary>
    [Fact]
    public void Views_WithTheirOwnBaseClassAreRead()
    {
        Write("Models.cs", """
            public class A { }
            public class B { }
            public abstract class SiteView<T> : Glass.Mapper.Sc.Web.Mvc.GlassView<T> { }
            """);
        Write("Views/A.cshtml", "@inherits SiteView<A>");
        Write("Views/B.cshtml", "\n@inherits Some.Package.OtherView<B>");
        Write("Views/C.cshtml", "@inherits SiteView<Missing>");

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Equal(["A"], report.Models.Select(model => model.Name));
        Assert.Equal(
            [new CodeLocation("Views/B.cshtml", 2), new CodeLocation("Views/C.cshtml", 1)],
            report.Unclear.Select(entry => entry.Location));
        Assert.StartsWith("'B' is the model of a view", report.Unclear[0].Reason, StringComparison.Ordinal);
        Assert.StartsWith("'Missing' is used as a Glass Mapper model", report.Unclear[1].Reason, StringComparison.Ordinal);
    }

    /// <summary>The configuration can name a base class of the project.</summary>
    [Theory]
    [InlineData("Glass.Mapper.Sc.Web.Mvc.GlassView", 1)]
    [InlineData("System.Web.Mvc.WebViewPage", 0)]
    public void Views_ReadTheBaseClassOfTheConfiguration(string parent, int models)
    {
        Write("Models.cs", $$"""
            namespace M
            {
                public class A { }
                public abstract class SiteView<T> : {{parent}}<T> { }
            }
            """);
        Write("Views/web.config", """
            <configuration><system.web.webPages.razor><pages pageBaseType="M.SiteView, M" /></system.web.webPages.razor></configuration>
            """);
        Write("Views/A.cshtml", "@model M.A");

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Equal(models, report.Models.Count);
        Assert.Equal(1 - models, report.Unclear.Count);
    }

    /// <summary>A model can be inside another type. Each class of the project is then listed.</summary>
    [Fact]
    public void Views_WithModelsInsideOtherTypesAreUnclear()
    {
        Write("Models.cs", "namespace M { public class A { } public class B { } public class C { } }");
        Write("Views/A.cshtml", "@model Tuple<M.A, M.B>");
        Write("Views/C.cshtml", "@model Dictionary<string, List<M.C>>");
        Write("Views/D.cshtml", "@model string");

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Empty(report.Models);
        Assert.Equal(["'A' is", "'B' is", "'C' is"], report.Unclear.Select(entry => entry.Reason[..6]));
    }

    /// <summary>A line in a Razor comment does not count, and the lines after it keep their numbers.</summary>
    [Fact]
    public void Views_IgnoreRazorComments()
    {
        Write("Models.cs", "namespace M { public class A { } public class B { } }");
        Write("Views/A.cshtml", "@*\n@model M.A\n*@\n@* @model M.A *@\n@model M.B");

        var report = CodeScanner.ScanFolder(_folder);

        var unclear = Assert.Single(report.Unclear);
        Assert.Equal(new CodeLocation("Views/A.cshtml", 5), unclear.Location);
        Assert.StartsWith("'B' is", unclear.Reason, StringComparison.Ordinal);
    }

    /// <summary>A configuration file that cannot be read does not stop the scan.</summary>
    [Fact]
    public void Views_WithABrokenConfigurationAreRead()
    {
        Write("Models.cs", "namespace Site { [Glass.Mapper.Sc.Configuration.Attributes.SitecoreType] public class A { } }");
        Write("Views/Web.config", "<configuration>");
        Write("Views/A.cshtml", "@model A");

        var report = CodeScanner.ScanFolder(_folder);

        Assert.Single(report.Models);
        Assert.Contains("does not show its namespace", Assert.Single(report.Unclear).Reason, StringComparison.Ordinal);
    }

    /// <summary>Build output and packages are skipped. A source folder with the name <c>packages</c> is not.</summary>
    [Fact]
    public void Folders_WithoutSourceCodeAreSkipped()
    {
        foreach (var folder in new[] { "bin", "obj", "node_modules", ".git", "lib/Bin", "packages", "old/packages/Some.1.0.0/content" })
        {
            Write($"{folder}/A.cs", "class A { }");
        }

        Write("old/packages/Some.1.0.0/Some.1.0.0.nupkg", string.Empty);

        Assert.Equal(1, CodeScanner.ScanFolder(_folder).Files);
    }

    /// <summary>The scan needs an existing folder.</summary>
    [Fact]
    public void ScanFolder_RejectsAMissingFolder()
        => Assert.Throws<DirectoryNotFoundException>(() => CodeScanner.ScanFolder(Path.Combine(_folder, "missing")));

    private void Write(string file, string text)
    {
        var path = Path.Combine(_folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
