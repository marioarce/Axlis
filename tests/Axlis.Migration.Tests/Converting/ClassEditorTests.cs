using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Scanning;
using Axlis.ORM.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Converting;

/// <summary>Tests for the changes to the text of a file. They compare the whole text.</summary>
public sealed class ClassEditorTests
{
    /// <summary>Only the converted parts change. Comments, regions and blank lines stay.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void ChangesOnlyTheConvertedParts(string newLine) => AssertConverted(
        """
        // License
        using System;
        using System.Collections.Generic;
        using Glass.Mapper.Sc.Configuration.Attributes;
        using Site.Core;

        namespace Site.Models
        {
            #region Models

            /// <summary>A banner.</summary>
            [SitecoreType(TemplateId = "x", AutoMap = true)]
            [Serializable]
            public class Banner : LegacyBase, IBanner
            {
                /// <summary>The title.</summary>
                [SitecoreField("Title")]
                public virtual string Title { get; set; } // shown  first

                public  virtual   string Text { get; protected set; } = "";


                public int Count() { return  1; }
            }

            #endregion
        }
        """.ReplaceLineEndings(newLine),
        """
        // License
        using System;
        using System.Collections.Generic;
        using Axlis.ORM.Attributes;
        using Axlis.ORM.Core.FieldTypes;
        using Site.Core;

        namespace Site.Models
        {
            #region Models

            /// <summary>A banner.</summary>
            [SitecoreTemplate("{00000000-0000-0000-0000-000000000001}")]
            [Serializable]
            public class Banner : ProjectItem, IBanner
            {
                /// <summary>The title.</summary>
                [SitecoreField("Title", FieldId = "{00000000-0000-0000-0000-000000000002}")]
                public virtual string Title
                {
                    get => TryGetOverride(out string value) ? value : GetField<TextField>("Title");
                    set => SetOverride(value);
                } // shown  first

                [SitecoreField("Text", FieldId = "{00000000-0000-0000-0000-000000000003}")]
                public  virtual   string Text
                {
                    get => TryGetOverride(out string value) ? value : GetField<TextField>("Text");
                    protected set => SetOverride(value);
                }


                public int Count() { return  1; }
            }

            #endregion
        }
        """.ReplaceLineEndings(newLine));

    /// <summary>Tabs, a class without a base, and imports inside the namespace.</summary>
    [Fact]
    public void KeepsTheStyleOfTheFile() => AssertConverted(
        "namespace Site.Models\n{\n\tusing Zebra;\n\tusing System;\n\n\tpublic class Banner\n\t{\n\t\tpublic string Title { get; }\n\t}\n}",
        "namespace Site.Models\n{\n\tusing Zebra;\n\tusing System;\n\tusing Axlis.ORM.Attributes;\n\tusing Axlis.ORM.Core.FieldTypes;\n\n"
            + "\t[SitecoreTemplate(\"{00000000-0000-0000-0000-000000000001}\")]\n\tpublic class Banner : ProjectItem\n\t{\n"
            + "\t\t[SitecoreField(\"Title\", FieldId = \"{00000000-0000-0000-0000-000000000002}\")]\n"
            + "\t\tpublic string Title => GetField<TextField>(\"Title\");\n\t}\n}");

    /// <summary>A file without imports gets them, and a comment of the class stays with the class.</summary>
    [Fact]
    public void FileWithoutUsings() => AssertConverted(
        "/// <summary>A banner.</summary>\npublic class Banner : IBanner { public string Title { get; } }\n",
        "using Axlis.ORM.Attributes;\nusing Axlis.ORM.Core.FieldTypes;\n\n/// <summary>A banner.</summary>\n"
            + "[SitecoreTemplate(\"{00000000-0000-0000-0000-000000000001}\")]\npublic class Banner : ProjectItem, IBanner { "
            + "[SitecoreField(\"Title\", FieldId = \"{00000000-0000-0000-0000-000000000002}\")] public string Title => GetField<TextField>(\"Title\"); }\n");

    /// <summary>When other code in the file needs Glass Mapper, its import stays and the attributes have full names.</summary>
    [Fact]
    public void GlassStaysWhenOtherCodeNeedsIt()
    {
        var result = Convert("""
            using Glass.Mapper.Sc.Configuration.Attributes;
            public class Banner { [SitecoreField] public string Title { get; } }
            [SitecoreType] public class Other { }
            """);

        Assert.Contains("using Glass.Mapper.Sc.Configuration.Attributes;", result, StringComparison.Ordinal);
        Assert.Contains("[Axlis.ORM.Attributes.SitecoreTemplate(", result, StringComparison.Ordinal);
        Assert.Contains("{ [Axlis.ORM.Attributes.SitecoreField(", result, StringComparison.Ordinal);
        Assert.Contains("[SitecoreType] public class Other", result, StringComparison.Ordinal);
        Assert.DoesNotContain("using Axlis.ORM.Attributes;", result, StringComparison.Ordinal);
    }

    /// <summary>A name that nothing declares can come from Glass Mapper, so its import stays.</summary>
    [Fact]
    public void GlassStaysWhenANameIsUnknown()
        => Assert.Contains(
            "using Glass.Mapper.Sc;",
            Convert("using Glass.Mapper.Sc;\npublic class Banner { public string Title { get; } public Unknown Other() { return null; } }"),
            StringComparison.Ordinal);

    /// <summary>A name that has another meaning in the file is written in full.</summary>
    [Theory]
    [InlineData("using Sitecore.Data.Fields;\n", "")]
    [InlineData("", "public class Uses { public ImageField Image; }")]
    [InlineData("", "public class TextField { }")]
    public void FullNames(string usings, string other)
    {
        var result = Convert(usings + "public class Banner { public string Title { get; } }\n" + other);

        Assert.Contains("GetField<Axlis.ORM.Core.FieldTypes.TextField>(\"Title\")", result, StringComparison.Ordinal);
        Assert.DoesNotContain("using Axlis.ORM.Core.FieldTypes;", result, StringComparison.Ordinal);
    }

    /// <summary>Other attributes in the same brackets stay.</summary>
    [Fact]
    public void OtherAttributesStay()
        => Assert.Contains(
            "    [Obsolete, SitecoreField(\"Title\", FieldId = \"{00000000-0000-0000-0000-000000000002}\")]\n    public string Title",
            Convert("using System;\nusing Glass.Mapper.Sc.Configuration.Attributes;\npublic class Banner\n{\n    [Obsolete, SitecoreField]\n    public string Title { get; }\n}\n"),
            StringComparison.Ordinal);

    /// <summary>A removed property goes with its documentation and its attribute.</summary>
    [Fact]
    public void RemovedProperty() => AssertConverted(
        """
        using Glass.Mapper.Sc.Configuration.Attributes;

        public class Banner
        {
            public int A;

            /// <summary>The ID.</summary>
            [SitecoreId]
            public virtual string Id { get; set; }

            public int B;
        }
        """,
        """
        using Axlis.ORM.Attributes;

        [SitecoreTemplate("{00000000-0000-0000-0000-000000000001}")]
        public class Banner : ProjectItem
        {
            public int A;

            public int B;
        }
        """);

    /// <summary>A property that hides a member of the base class says so.</summary>
    [Theory]
    [InlineData("public virtual string Title", "public new virtual string Title")]
    [InlineData("public string Title", "public new string Title")]
    [InlineData("string Title", "new string Title")]
    [InlineData("public new string Title", "public new string Title")]
    [InlineData("public override string Title", "public override string Title")]
    public void HiddenMember(string before, string after)
        => Assert.Contains($" {after} =>", Convert($"public class Banner {{ {before} {{ get; }} }}", hidesMember: true), StringComparison.Ordinal);

    /// <summary>A comment inside a property would be lost.</summary>
    [Theory]
    [InlineData("public string Title { get; /* old */ set; }", true)]
    [InlineData("public string Title { get; set; } // old", false)]
    [InlineData("/* old */ public string Title\n{\n    get;\n    set;\n}", false)]
    public void CommentInsideAProperty(string code, bool hasProblem)
        => Assert.Equal(hasProblem, ClassEditor.FindProblem(GetProperties(Parse($"class A {{ {code}\n }}").GetRoot()).Single()) != null);

    /// <summary>The known names are those of the real assembly.</summary>
    [Fact]
    public void KnownTypes_AreThoseOfTheAssemblies()
    {
        var types = typeof(ExtendedItem).Assembly.GetExportedTypes().Concat(typeof(ORM.IExtendedItem).Assembly.GetExportedTypes())
            .Where(type => !type.IsNested)
            .ToLookup(type => type.Namespace!, type => type.Name.Split('`')[0]);

        // The bridge is for Sitecore, so the migration tool does not reference it.
        Assert.All(FileNames.Types.Where(entry => entry.Key != FileNames.Bridge), entry => Assert.Equal(types[entry.Key].Order(StringComparer.Ordinal), entry.Value.Order(StringComparer.Ordinal)));
    }

    private static void AssertConverted(string before, string after) => Assert.Equal(after, Convert(before));

    // Converts the class Banner. A property Id is removed.
    private static string Convert(string code, bool hidesMember = false)
    {
        var tree = Parse(code);
        var compilation = CSharpCompilation.Create(
            "Test",
            [tree, Parse("public class LegacyBase { } public interface IBanner { } namespace Site.Core { }")],
            [.. PlatformReferences.All, KnownLibraries.Compilation.ToMetadataReference()],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var model = compilation.GetSemanticModel(tree);
        var root = tree.GetCompilationUnitRoot();
        var banner = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(type => type.Identifier.ValueText == "Banner");
        var removed = GetProperties(banner).Where(property => property.Identifier.ValueText == "Id").ToList();
        var oldBase = banner.BaseList?.Types.FirstOrDefault(type => type.ToString() == "LegacyBase");
        var edit = new ClassEdit(banner, Id(1), "ProjectItem", oldBase, [], removed);
        edit = edit with
        {
            Properties = GetProperties(banner).Except(removed)
                .Select((property, index) => new PropertyEdit(property, Field(index + 2, property.Identifier.ValueText), null!, hidesMember))
                .ToList(),
        };
        var names = new FileNames(root, model, ClassEditor.GetOldAttributes(edit, model).ToHashSet());
        edit = edit with
        {
            Properties = edit.Properties
                .Select(property => property with
                {
                    Reader = FieldReader.Create(model.GetDeclaredSymbol(property.Syntax)!.Type, property.Field, false, new Names(names), property.Syntax.Type.ToString()),
                })
                .ToList(),
        };
        return new ClassEditor(root, model, names).Apply([edit]);
    }

    private static SyntaxTree Parse(string code) => CSharpSyntaxTree.ParseText(code);

    private static IEnumerable<PropertyDeclarationSyntax> GetProperties(SyntaxNode node) => node.DescendantNodes().OfType<PropertyDeclarationSyntax>();

    private sealed class Names(FileNames names) : ITypeNames
    {
        public INamedTypeSymbol? FindClass(ITypeSymbol type, out string? problem) => throw new NotSupportedException();

        public string Write(ITypeSymbol type) => throw new NotSupportedException();

        public string WriteFieldClass(string name) => names.WriteFieldClass(name);

        public string WriteBridge() => names.WriteBridge();
    }
}
