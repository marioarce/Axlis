using Axlis.Migration.Catalog;
using Axlis.Migration.Mapping;
using Axlis.Migration.Scanning;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Mapping;

/// <summary>Tests for the rules that link a model to a template. Each rule also has a case where it almost applies.</summary>
public sealed class ModelMapperTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("axlis-map-").FullName;

    /// <summary>An ID in the code is an answer, also when the name says something else.</summary>
    [Theory]
    [InlineData("""TemplateId = "{00000000-0000-0000-0000-000000000001}", AutoMap = true""")]
    [InlineData("""true, "00000000-0000-0000-0000-000000000001" """)]
    [InlineData("TemplateId = Ids.Hero")]
    public void AnIdInTheCodeIsAMatch(string arguments)
    {
        var model = MapOne(
            $$"""
            static class Ids { public const string Hero = "{00000000-0000-0000-0000-000000000001}"; }
            [SitecoreType({{arguments}})] public class Banner { public virtual string Other { get; set; } }
            """,
            Template(1, "Hero"),
            Template(2, "Banner"));

        Assert.Equal(MappingState.Matched, model.State);
        Assert.Equal(Id(1), model.TemplateId);
        Assert.Equal("/sitecore/templates/Project/Sample/Hero", model.Template);
    }

    /// <summary>An ID that does not lead to a template prevents a match by name. If its value is not known, the name gives candidates.</summary>
    [Theory]
    [InlineData("\"{00000000-0000-0000-0000-000000000009}\"", "has the template ID 00000000-0000-0000-0000-000000000009, but the catalog")]
    [InlineData("Package.Ids.Banner", "has the template ID 'Package.Ids.Banner', which is not an ID", "Banner")]
    public void AnIdWithoutATemplateIsOnlySuggested(string id, string reason, params string[] candidates)
    {
        var model = MapOne(
            $$"""[SitecoreType(TemplateId = {{id}})] public class Banner { public virtual string Title { get; set; } }""",
            Template(2, "Banner", null, Field(20, "Title")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Equal(candidates, model.Candidates.Select(candidate => candidate.Template.Split('/')[^1]));
        Assert.Contains(reason, model.Reason, StringComparison.Ordinal);
    }

    /// <summary>The interface of a class can have the ID. An interface with another name can stand for a base template.</summary>
    [Theory]
    [InlineData("IBanner", MappingState.Matched)]
    [InlineData("IHasTitle", MappingState.Unmatched)]
    public void TheInterfaceOfTheSameNameCanHaveTheId(string name, MappingState expected)
    {
        var model = MapOne(
            $$"""
            [SitecoreType(TemplateId = "{00000000-0000-0000-0000-000000000001}")] public interface {{name}} { }
            [SitecoreType] public class Banner : {{name}} { }
            """,
            Template(1, "Hero"));

        Assert.Equal(expected, model.State);
    }

    /// <summary>A map in code says the same as attributes. Its constants are often static fields.</summary>
    [Fact]
    public void AMapInCodeHasTheIdAndTheFields()
    {
        const string Code = """
            using Glass.Mapper.Sc.Maps;
            public static class Ids { public static readonly Guid Hero = new Guid("{00000000-0000-0000-0000-000000000001}"); }
            public interface IHero { string Title { get; set; } string Kind { get; set; } string Url { get; set; } }
            public interface IWideHero : IHero { string Text { get; set; } }
            public class HeroMap : SitecoreGlassMap<IHero>
            {
                public override void Configure() => Map(config =>
                {
                    config.TemplateId(Ids.Hero);
                    config.Field(x => x.Title).Setting(1).FieldName("Main Title");
                    config.Info(x => x.Kind, SitecoreInfoType.TemplateName);
                    config.Field(f => f.Url);
                });
            }
            public class WideHeroMap : SitecoreGlassMap<IWideHero>
            {
                public override void Configure() => Map(config => { ImportMap<IHero>(); config.AutoMap(); });
            }
            """;

        var report = Scan(Code);

        Assert.Equal(["{00000000-0000-0000-0000-000000000001}", null], report.Models.Select(model => model.TemplateId));
        Assert.Equal([new("Title", "Main Title"), new("Url")], report.Models[0].Fields);
        Assert.Equal([new("Text"), new("Title", "Main Title"), new("Url")], report.Models[1].Fields);
    }

    /// <summary>Synthesis writes the ID on the generated interface. The class is the model.</summary>
    [Fact]
    public void ASynthesisModelIsMatchedByItsId()
    {
        var model = MapOne(
            """
            [Synthesis.Synchronization.RepresentsSitecoreTemplate("{00000000-0000-0000-0000-000000000001}", "signature")]
            public partial interface IArticleItem : Synthesis.IStandardTemplateItem { }
            public partial class Article : Synthesis.StandardTemplateItem, IArticleItem { }
            """,
            Template(1, "News Article"));

        Assert.Equal("N.Article", model.Model);
        Assert.Equal(MappingState.Matched, model.State);
        Assert.Equal(Id(1), model.TemplateId);
    }

    /// <summary>The name and all properties together are complete evidence. Inherited fields count.</summary>
    [Fact]
    public void TheNameWithAllPropertiesIsAMatch()
    {
        var model = MapOne(
            """
            public abstract class Base
            {
                public virtual Guid Id { get; set; }
                public virtual string Url { get; set; }
                [SitecoreField("__Sortorder")] public virtual int Order { get; set; }
                public virtual string title { get; set; }
            }
            [SitecoreType] public class HeroBanner : Base
            {
                [SitecoreField("Main Text")] public virtual string Body { get; set; }
                [SitecoreField(FieldId = "{00000000-0000-0000-0000-000000000021}")] public virtual string Any { get; set; }
                [SitecoreChildren] public virtual IEnumerable<string> Links { get; set; }
                [SitecoreIgnore] public string Css { get; set; }
                public Sitecore.Data.Items.Item Item { get; set; }
                public string Upper => title + Body;
            }
            """,
            "N.HeroBanner",
            Template(1, "Titled", null, Field(10, "Title")),
            Template(2, "Hero-Banner", [Id(1)], Field(20, "Main Text"), Field(21, "Renamed")));

        Assert.Equal(MappingState.Matched, model.State);
        Assert.Equal(Id(2), model.TemplateId);
        Assert.Equal("The name is the same, and all 3 properties are fields of the template.", model.Reason);
    }

    /// <summary>A property without a field makes the match uncertain. The reason names it.</summary>
    [Fact]
    public void TheNameWithAMissingPropertyIsSuggested()
    {
        var model = MapOne(
            """
            [SitecoreType] public class Banner
            {
                public virtual string Title { get; set; }
                public virtual string SubTitle { get; set; }
                public virtual string Missing { get; set; }
            }
            """,
            Template(1, "Banner", [Id(8)], Field(10, "Title"), Field(11, "Sub Title")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Equal(
            "The name is the same, but these properties are not fields of the template: Missing, SubTitle (the template has 'Sub Title')."
            + " The catalog does not have all base templates of this template.",
            model.Reason);
        Assert.Equal([new TemplateCandidate(Id(1), "/sitecore/templates/Project/Sample/Banner", 1, 3)], model.Candidates);
    }

    /// <summary>A missing standard template is no reason why a field of the project is not there.</summary>
    [Fact]
    public void TheStandardTemplateAloneIsNoMissingBase()
    {
        var model = MapOne(
            "[SitecoreType] public class Banner { public virtual string Missing { get; set; } }",
            Template(1, "Banner", [TemplateCatalog.StandardTemplateId], Field(10, "Title")));

        Assert.DoesNotContain("base templates", model.Reason, StringComparison.Ordinal);
    }

    /// <summary>The name alone does not prove anything, and neither does a model whose properties are not all known.</summary>
    [Theory]
    [InlineData("public class Banner { }", "has no properties that read a field")]
    [InlineData("public class Banner : Package.Base { public virtual string Title { get; set; } }", "is not in this folder")]
    [InlineData("public interface IBanner : Package.IBase { string Title { get; set; } }", "is not in this folder")]
    public void TheNameWithoutKnownPropertiesIsSuggested(string code, string reason)
    {
        var model = MapOne("[SitecoreType] " + code, Template(1, "Banner", null, Field(10, "Title")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Contains(reason, model.Reason, StringComparison.Ordinal);
        Assert.Single(model.Candidates);
    }

    /// <summary>A class has to declare the properties of its interfaces, so an unknown interface hides nothing.</summary>
    [Fact]
    public void AnUnknownInterfaceOfAClassDoesNotPreventAMatch()
    {
        var model = MapOne(
            "[SitecoreType] public class Banner : IFromPackage { public virtual string Title { get; set; } }",
            Template(1, "Banner", null, Field(10, "Title")));

        Assert.Equal(MappingState.Matched, model.State);
    }

    /// <summary>Two templates with the name are never a match, also if only one has the properties.</summary>
    [Fact]
    public void TwoTemplatesWithTheNameAreSuggested()
    {
        var model = MapOne(
            "[SitecoreType] public class Banner { public virtual string Title { get; set; } }",
            Template(1, "Banner"),
            Template(2, "banner", null, Field(20, "Title")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Equal("2 templates have this name.", model.Reason);
        Assert.Equal([Id(2), Id(1)], model.Candidates.Select(candidate => candidate.TemplateId));
    }

    /// <summary>Without the ending of the class name, the name is only a hint.</summary>
    [Theory]
    [InlineData("BannerModel")]
    [InlineData("BannerViewModel")]
    [InlineData("BannerDatasource")]
    public void ANameWithAnEndingIsSuggested(string name)
    {
        var model = MapOne(
            $$"""[SitecoreType] public class {{name}} { public virtual string Title { get; set; } }""",
            Template(1, "Banner", null, Field(10, "Title")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Equal("The name is the same without the ending of the class name, and the only property is a field of the template.", model.Reason);
    }

    /// <summary>A template that has the whole class name wins over one without the ending.</summary>
    [Fact]
    public void ATemplateWithTheWholeNameWins()
    {
        var model = MapOne(
            "[SitecoreType] public class MenuItem { public virtual string Title { get; set; } }",
            Template(1, "Menu", null, Field(10, "Title")),
            Template(2, "Menu Item", null, Field(20, "Title")));

        Assert.Equal(Id(2), model.TemplateId);
    }

    /// <summary>Fields alone never give a match, also if one template has all of them.</summary>
    [Fact]
    public void FieldsAloneAreSuggested()
    {
        var model = MapOne(
            "[SitecoreType] public class Promo { public virtual string Title { get; set; } public virtual string Text { get; set; } }",
            Template(1, "A", null, Field(10, "Title"), Field(11, "Other"), Field(12, "More")),
            Template(2, "B", null, Field(20, "Title"), Field(21, "Text")),
            Template(3, "C", null, Field(30, "Text")),
            Template(4, "D", null, Field(40, "Title")),
            Template(5, "E", null, Field(50, "Other5")));

        Assert.Equal(MappingState.Suggested, model.State);
        Assert.Equal("No template has this name. 4 templates have at least half of the properties. The best 3 are listed.", model.Reason);
        Assert.Equal([Id(2), Id(3), Id(4)], model.Candidates.Select(candidate => candidate.TemplateId));
    }

    /// <summary>Fewer than half of the properties are not worth a suggestion.</summary>
    [Fact]
    public void TooFewFieldsAreUnmatched()
    {
        var model = MapOne(
            """
            [SitecoreType] public class Promo
            {
                public virtual string Title { get; set; }
                public virtual string Text { get; set; }
                public virtual string Theme { get; set; }
            }
            """,
            Template(1, "A", null, Field(10, "Title")));

        Assert.Equal(MappingState.Unmatched, model.State);
        Assert.Empty(model.Candidates);
    }

    /// <summary>An interface follows its class, and a converted class needs no entry.</summary>
    [Fact]
    public void OnlyModelsToConvertAreMapped()
    {
        var result = Map(
            """
            [SitecoreType] public interface IBanner { }
            [SitecoreType] public class Banner : IBanner { }
            [SitecoreType] public interface IPromo { }
            [SitecoreType] public interface ITeaser { }
            public class Teaser : Axlis.ORM.Core.ExtendedItem, ITeaser { }
            [SitecoreType] public class Card { }
            [SitecoreType] public class WideCard : Card { }
            """);

        Assert.Equal(["N.Banner", "N.Card", "N.IPromo", "N.WideCard"], result.Models.Select(model => model.Model));
        Assert.Equal(["N.Card"], result.Models.Where(model => model.Reason!.Contains("convert it by hand", StringComparison.Ordinal)).Select(model => model.Model));
    }

    /// <summary>Two models for one template are allowed, and listed.</summary>
    [Fact]
    public void ATemplateWithTwoModelsIsListed()
    {
        const string Id1 = "\"{00000000-0000-0000-0000-000000000001}\"";
        var result = Map(
            $$"""
            [SitecoreType(TemplateId = {{Id1}})] public class Banner { }
            [SitecoreType(TemplateId = {{Id1}})] public class SmallBanner { }
            """,
            null,
            Template(1, "Banner"));

        var shared = Assert.Single(result.SharedTemplates);
        Assert.Equal(["N.Banner", "N.SmallBanner"], shared.Models);
    }

    /// <summary>A decision stays, also if the catalog or the code no longer has its part. A person hears about it.</summary>
    [Fact]
    public void DecisionsAreKept()
    {
        var previous = new[]
        {
            new MappedModel { Model = "N.Banner", State = MappingState.Confirmed, TemplateId = Id(7), Template = "/old" },
            new MappedModel { Model = "N.Gone", State = MappingState.Skipped },
            new MappedModel { Model = "N.GoneToo", State = MappingState.Suggested, Reason = "Any." },
            new MappedModel { Model = "N.Promo", State = MappingState.Matched, TemplateId = Id(7), Template = "/old" },
            new MappedModel { Model = "N.Teaser", State = MappingState.Confirmed, TemplateId = Id(1), Template = "/old" },
        };

        var result = Map(
            """
            [SitecoreType] public class Banner { public virtual string Title { get; set; } }
            [SitecoreType] public class Promo { }
            public class Teaser : Axlis.ORM.Core.ExtendedItem { }
            """,
            previous,
            Template(1, "Banner", null, Field(10, "Title")));

        Assert.Equal(
            [("N.Banner", MappingState.Confirmed), ("N.Gone", MappingState.Skipped), ("N.Promo", MappingState.Unmatched)],
            result.Models.Select(model => (model.Model, model.State)));
        Assert.Equal(
            [
                "'N.Banner' is confirmed for '/old', but the catalog does not have this template any more.",
                "'N.Gone' is skipped, but the folder does not have it any more. It may have a new name.",
            ],
            result.Notes);
    }

    /// <summary>A class that only a view names may be a model. It gets an entry when a person says so.</summary>
    [Fact]
    public void AnUnclearClassHasNoEntryUntilAPersonDecides()
    {
        const string Code = "public class Hero { public virtual Card Card { get; set; } } public class Card { }";
        File.WriteAllText(Path.Combine(_folder, "Hero.cshtml"), "@model N.Hero");

        var before = Map(Code);
        var after = Map(Code, before.Models.Append(new MappedModel
        {
            Model = "N.Hero",
            State = MappingState.Confirmed,
            TemplateId = Id(1),
            Template = "/hero",
        }));

        Assert.Empty(before.Models);
        Assert.Equal("N.Hero", Assert.Single(before.PossibleModels).Model);
        Assert.Equal(["N.Card", "N.Hero"], after.Models.Select(model => model.Model));
        Assert.Empty(after.PossibleModels);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>An interface that is only a base of other interfaces needs no class, so it has no entry.</summary>
    [Theory]
    [InlineData("", false)]
    // A map describes a model. It does not ask for it.
    [InlineData("public class BaseMap : Glass.Mapper.Sc.Maps.SitecoreGlassMap<IBase> { public override void Configure() { } }", false)]
    [InlineData("[SitecoreType] public class Other { public virtual IBase Link { get; set; } }", true)]
    [InlineData("[SitecoreType] public class Other { public virtual IEnumerable<IBase> Links { get; set; } }", true)]
    [InlineData("public class Reader { public void Read(Glass.Mapper.Sc.ISitecoreService service) => service.GetItem<IBase>(\"/\"); }", true)]
    public void AnInterfaceThatIsOnlyABase_HasNoEntry(string use, bool expected)
    {
        var result = Map(
            $$"""
            [SitecoreType] public interface IBase { string Title { get; set; } }
            [SitecoreType] public interface IBanner : IBase { }
            [SitecoreType] public class Holder { public virtual IBanner Banner { get; set; } }
            {{use}}
            """);

        Assert.Equal(expected, result.Models.Any(model => model.Model == "N.IBase"));
        Assert.Contains(result.Models, model => model.Model == "N.IBanner");
        Assert.Equal(expected ? 0 : 1, result.BaseInterfaces);
    }

    /// <summary>The decision of a person stays, also for an interface that is only a base.</summary>
    [Fact]
    public void ADecisionForABaseInterface_Stays()
    {
        const string Code = """
            [SitecoreType] public interface IBase { string Title { get; set; } }
            [SitecoreType] public interface IBanner : IBase { }
            [SitecoreType] public class Holder { public virtual IBanner Banner { get; set; } }
            """;

        var result = Map(Code, [new MappedModel { Model = "N.IBase", State = MappingState.Skipped }]);

        Assert.Equal(MappingState.Skipped, result.Models.Single(model => model.Model == "N.IBase").State);
        Assert.Equal(0, result.BaseInterfaces);
    }

    private MappedModel MapOne(string code, params CatalogTemplate[] templates) => Assert.Single(Map(code, null, templates).Models);

    private MappedModel MapOne(string code, string model, params CatalogTemplate[] templates)
        => Map(code, null, templates).Models.Single(entry => entry.Model == model);

    private MappingResult Map(string code, IEnumerable<MappedModel>? previous = null, params CatalogTemplate[] templates)
    {
        var confirmed = (previous ?? []).Where(entry => entry.State == MappingState.Confirmed).Select(entry => entry.Model);
        return ModelMapper.Map(Scan(code, confirmed), new TemplateCatalog(templates), previous);
    }

    private ScanReport Scan(string code, IEnumerable<string>? confirmed = null)
    {
        File.WriteAllText(
            Path.Combine(_folder, "Models.cs"),
            $"using System; using System.Collections.Generic; using Glass.Mapper.Sc.Configuration.Attributes; namespace N {{ {code} }}");
        return CodeScanner.ScanFolder(_folder, confirmed ?? []);
    }
}
