using Axlis.Migration.Mapping;
using Axlis.Migration.Planning;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Planning;

/// <summary>Tests for the order of a migration and for its progress.</summary>
public sealed class MigrationPlannerTests : IDisposable
{
    // Four levels: Link and Tree, then Card and Video, then the circle of Teaser and Topic, then Row with Page.
    private const string Site = """
        [SitecoreType] public class Link { public virtual string Text { get; set; } }
        [SitecoreType] public class Tree { public virtual IEnumerable<Tree> Nodes { get; set; } }
        [SitecoreType] public interface IHasLink { Link Link { get; set; } }
        [SitecoreType] public class Card : IHasLink { public virtual Link Link { get; set; } }
        [SitecoreType] public class Video : IHasLink { public virtual Link Link { get; set; } public string Embed() { return ""; } }
        [SitecoreType] public class Teaser { public virtual IHasLink Main { get; set; } public virtual Topic Topic { get; set; } }
        [SitecoreType] public class Topic { public virtual Teaser[] Teasers { get; set; } }
        [SitecoreType] public abstract class Row { public virtual Topic Topic { get; set; } }
        [SitecoreType] public class Page : Row { }
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-plan-").FullName;

    /// <summary>A model comes after its base and the types of its properties. A circle stays together.</summary>
    [Fact]
    public void Plan_PutsNeededModelsFirst()
    {
        var plan = Plan(Site);

        Assert.Equal(["Link Tree", "Card Video", "Teaser Topic", "Page Row"], GetBatches(plan));
        Assert.Equal([1, 2, 3, 4], plan.Batches.Select(batch => batch.Number));
        Assert.All(plan.Batches, batch => Assert.True(batch.IsReady));
    }

    /// <summary>Only a circle can be larger than a batch.</summary>
    [Fact]
    public void Plan_SplitsLevelsButNotCircles()
        => Assert.Equal(["Link", "Tree", "Card", "Video", "Teaser Topic", "Page Row"], GetBatches(Plan(Site, size: 1)));

    /// <summary>
    /// A base class without a template is often shared by all models, so it does not put them in one batch. A person
    /// writes its replacement.
    /// </summary>
    [Theory]
    [InlineData(MappingState.Suggested)]
    [InlineData(MappingState.Unmatched)]
    public void Plan_DoesNotTieTheModelsOfABaseWithoutTemplate(MappingState state)
    {
        var plan = Plan(
            """
            [SitecoreType] public class Base { }
            [SitecoreType] public class A : Base { }
            [SitecoreType] public class B : Base { }
            """,
            entry => entry.Model == "N.Base" ? new MappedModel { Model = entry.Model, State = state } : entry,
            size: 1);

        Assert.Equal(["Base", "A", "B"], GetBatches(plan));
    }

    /// <summary>A derived class that is skipped is listed, because its base cannot be converted alone.</summary>
    [Fact]
    public void Plan_ListsASkippedDerivedClass()
    {
        var plan = Plan(
            "[SitecoreType] public class Row { } [SitecoreType] public class Page : Row { }",
            entry => entry.Model == "N.Page" ? new MappedModel { Model = entry.Model, State = MappingState.Skipped } : entry);

        var skipped = Assert.Single(plan.SkippedDependencies);
        Assert.Equal("N.Page", skipped.Model);
        Assert.Equal(["N.Row"], skipped.NeededBy);
    }

    /// <summary>Models of one folder stay together, then the name decides.</summary>
    [Fact]
    public void Plan_KeepsFoldersTogether()
    {
        Write("b/One.cs", "[SitecoreType] public class A { }");
        Write("a/Two.cs", "[SitecoreType] public class Z { } [SitecoreType] public class M { }");

        Assert.Equal(["M Z", "A"], GetBatches(Plan(string.Empty, size: 2)));
    }

    /// <summary>A property with an interface that all models have can be any model, so it gives no order.</summary>
    [Fact]
    public void Plan_IgnoresAnInterfaceThatTheModelHasItself()
    {
        var plan = Plan("""
            [SitecoreType] public interface IAny { }
            [SitecoreType] public class A : IAny { public virtual IEnumerable<IAny> Related { get; set; } }
            [SitecoreType] public class B : IAny { public virtual A Main { get; set; } }
            """);

        Assert.Equal(["A", "B"], GetBatches(plan));
        Assert.Equal([new("N.IAny", 1)], plan.Batches[0].OpenReferences);
        Assert.Empty(plan.Batches[1].OpenReferences);
    }

    /// <summary>Such a property needs no bridge once all other classes with the interface are converted.</summary>
    [Fact]
    public void Plan_CountsPropertiesThatCanHoldAnyModelOnlyWhileTheyCan()
    {
        const string Code = """
            [SitecoreType] public interface IAny { }
            [SitecoreType] public class A : IAny { public virtual IAny First { get; set; } public virtual IAny Second { get; set; } }
            [SitecoreType] public class B : IAny { public virtual IAny Other { get; set; } }
            """;

        Assert.Equal([new("N.IAny", 1)], Plan(Code, size: 1).Batches[1].OpenReferences);
        Assert.Equal([new("N.IAny", 2)], Plan(Code, size: 1).Batches[0].OpenReferences);
        Assert.Empty(Plan(Code).Batches[0].OpenReferences);
    }

    /// <summary>A batch is ready when every model has its template. Own code is shown for review.</summary>
    [Fact]
    public void Plan_ShowsWhatABatchNeeds()
    {
        var plan = Plan(Site, entry => entry.Model == "N.Video"
            ? new MappedModel { Model = entry.Model, State = MappingState.Suggested, Reason = "Any." }
            : entry);

        Assert.Equal([true, false, true, true], plan.Batches.Select(batch => batch.IsReady));
        var video = plan.Batches[1].Models[1];
        Assert.Equal(["Embed"], video.OwnLogic);
        Assert.Equal(new CodeLocation("Models.cs", 5), video.Location);
    }

    /// <summary>The old library cannot create a converted class for a property that names the class.</summary>
    [Fact]
    public void Plan_ShowsPropertiesThatNameAClassOfTheBatch()
    {
        var plan = Plan(Site);

        Assert.Equal([new("N.Card", "Link", "N.Link"), new("N.Video", "Link", "N.Link")], plan.Batches[0].NamedDirectly);
        Assert.Empty(plan.Batches[1].NamedDirectly);
        Assert.Equal([new("N.Row", "Topic", "N.Topic")], plan.Batches[2].NamedDirectly);
    }

    /// <summary>A skipped model holds nothing up, but the models that need it are listed.</summary>
    [Fact]
    public void Plan_ListsSkippedModelsThatAreNeeded()
    {
        var plan = Plan(Site, entry => entry.Model is "N.Link" or "N.Page"
            ? new MappedModel { Model = entry.Model, State = MappingState.Skipped }
            : entry);

        Assert.Equal(["Card Tree Video", "Teaser Topic", "Row"], GetBatches(plan));
        Assert.Equal(["N.Link", "N.Page"], plan.SkippedDependencies.Select(skipped => skipped.Model));
        Assert.Equal(["N.Card", "N.Video"], plan.SkippedDependencies[0].NeededBy);
        Assert.Equal(["N.Row"], plan.SkippedDependencies[1].NeededBy);
    }

    /// <summary>Converting a class is enough. The mapping file does not change.</summary>
    [Fact]
    public void AConvertedClassMovesFromThePlanToTheStatus()
    {
        var mapping = MapAll(Scan(Site));
        var before = MigrationPlanner.GetStatus(Scan(Site), mapping);
        var code = Site.Replace(
            "[SitecoreType] public class Link { public virtual string Text { get; set; } }",
            """[Axlis.ORM.Attributes.SitecoreTemplate("{00000000-0000-0000-0000-000000000001}")] public class Link : Axlis.ORM.Core.ExtendedItem { }""",
            StringComparison.Ordinal);

        var after = MigrationPlanner.GetStatus(Scan(code), mapping);
        var plan = MigrationPlanner.CreatePlan(Scan(code), mapping);

        Assert.Equal((0, 8, 8, 0), (before.Converted, before.Ready, before.Total, before.Percentage));
        Assert.Equal((1, 7, 8, 12), (after.Converted, after.Ready, after.Total, after.Percentage));
        Assert.Equal(["Card Tree Video", "Teaser Topic", "Page Row"], GetBatches(plan));
        Assert.Empty(after.Difference.Outdated);
    }

    /// <summary>The counts add up, and entries that no longer fit are listed apart.</summary>
    [Fact]
    public void Status_CountsEachModelOnce()
    {
        var status = MigrationPlanner.GetStatus(
            Scan("""
                [SitecoreType] public class A { }
                [SitecoreType] public class B { }
                [SitecoreType] public class C { }
                [SitecoreType] public class D { }
                public class Page { void Load(Glass.Mapper.Sc.ISitecoreService service) { service.GetItem<A>("/a"); } }
                """),
            new MappingFile("src", "templates.json",
            [
                new() { Model = "N.A", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/a" },
                new() { Model = "N.B", State = MappingState.Unmatched },
                new() { Model = "N.C", State = MappingState.Skipped },
                new() { Model = "N.Gone", State = MappingState.Suggested },
                new() { Model = "N.Renamed", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/a" },
            ]));

        Assert.Equal((0, 1, 1, 1, 3), (status.Converted, status.Ready, status.NeedsPerson, status.Skipped, status.Total));
        Assert.Equal(["N.D"], status.Difference.NotInFile);
        Assert.Equal(["N.Gone"], status.Difference.Outdated);
        Assert.Equal(["N.Renamed"], status.Difference.GoneDecisions);
        Assert.Equal((4, 1, false), (status.OldModels, status.OldLibraryCalls, status.CanRemoveOldLibrary));
    }

    /// <summary>Without old models and calls, the old library can go. An empty project has no percentage.</summary>
    [Fact]
    public void Status_KnowsWhenTheOldLibraryIsNotUsed()
    {
        var status = MigrationPlanner.GetStatus(Scan("public class Other { }"), new MappingFile("src", "templates.json", []));

        Assert.True(status.CanRemoveOldLibrary);
        Assert.Null(status.Percentage);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static List<string> GetBatches(MigrationPlan plan)
        => plan.Batches.Select(batch => string.Join(' ', batch.Models.Select(model => model.Model[2..]))).ToList();

    // Every model that needs an entry gets a template.
    private static MappingFile MapAll(ScanReport report, Func<MappedModel, MappedModel>? change = null)
        => new("src", "templates.json", ModelMapper.Map(report, new([])).Models
            .Select(entry => new MappedModel { Model = entry.Model, State = MappingState.Matched, TemplateId = Id(1), Template = "/any" })
            .Select(entry => change?.Invoke(entry) ?? entry));

    private MigrationPlan Plan(string code, Func<MappedModel, MappedModel>? change = null, int size = 10)
    {
        var report = Scan(code);
        return MigrationPlanner.CreatePlan(report, MapAll(report, change), size);
    }

    private ScanReport Scan(string code)
    {
        Write("Models.cs", code);
        return CodeScanner.ScanFolder(_folder);
    }

    private void Write(string file, string code)
    {
        var path = Path.Combine(_folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path, $"using System.Collections.Generic; using Glass.Mapper.Sc.Configuration.Attributes; namespace N {{ {code} }}");
    }
}
