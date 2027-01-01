using System.Collections.Specialized;
using System.Globalization;
using System.Reflection;
using Axlis.Migration.Catalog;
using Axlis.Migration.Converting;
using Axlis.Migration.Scanning;
using Axlis.ORM.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axlis.Migration.Tests.Converting;

/// <summary>
/// Compiles converted properties with C# 7.3 against the real <c>Axlis.ORM.Core</c>, and reads and writes them.
/// </summary>
public sealed class ConvertedPropertyTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Collections.Specialized;
        using System.Linq;
        using Axlis.ORM.Bridge.GlassMapper;
        using Axlis.ORM.Core;
        using Axlis.ORM.Core.FieldTypes;
        """;

    private const string Models = """
        public interface IStyle { }
        public class Style : ExtendedItem, IStyle { }
        public enum Tone { Plain, Loud }
        // Stands for the class of the bridge. The migration tool does not reference the bridge.
        namespace Axlis.ORM.Bridge.GlassMapper
        {
            public static class GlassBridge
            {
                public static T Read<T>(ExtendedItem model, [System.Runtime.CompilerServices.CallerMemberName] string property = "")
                {
                    if (property != "P")
                    {
                        throw new InvalidOperationException(property);
                    }

                    return typeof(T) == typeof(System.Text.StringBuilder) ? (T)(object)new System.Text.StringBuilder("made") : default(T);
                }
            }
        }
        // Stands for Sitecore.DateUtil, with a server that is six hours behind UTC.
        namespace Sitecore
        {
            public static class DateUtil
            {
                public static DateTime ToServerTime(DateTime time)
                    => DateTime.SpecifyKind(time.Kind == DateTimeKind.Utc ? time.AddHours(-6) : time, DateTimeKind.Unspecified);
            }
        }
        """;

    /// <summary>Plain types have the value of the field, and a value that was set wins.</summary>
    [Theory]
    [InlineData("string", "Single-Line Text", "a \"b\"", "a \"b\"")]
    [InlineData("string", "Single-Line Text", null, null)]
    [InlineData("string", "Rich Text", "<p>resolved</p>", "<p>resolved</p>")]
    [InlineData("string", "General Link", "<link />", "<link />")]
    [InlineData("string", "Droplist", "Red", "Red")]
    [InlineData("bool", "Checkbox", "1", true)]
    [InlineData("bool", "Checkbox", null, false)]
    [InlineData("bool?", "Checkbox", "1", true)]
    [InlineData("bool?", "Checkbox", "0", false)]
    [InlineData("bool?", "Checkbox", "", null)]
    [InlineData("int", "Integer", "42", 42)]
    [InlineData("int", "Integer", "", 0)]
    [InlineData("int?", "Number", "42", 42)]
    [InlineData("int?", "Single-Line Text", "", null)]
    [InlineData("double", "Number", "1.5", 1.5)]
    [InlineData("double?", "Number", "", null)]
    [InlineData("float", "Number", "1.5", 1.5f)]
    [InlineData("float?", "Number", "1.5", 1.5f)]
    [InlineData("float?", "Number", "", null)]
    [InlineData("decimal", "Number", "1.5", "1.5")]
    [InlineData("decimal?", "Number", "1.5", "1.5")]
    [InlineData("decimal?", "Number", "", null)]
    public void PlainType(string type, string fieldType, string? text, object? expected)
    {
        var property = Compile(type, fieldType);
        var model = property.Create(new ItemTemplateField("F", "My Field", text, "TextField"));

        var value = property.Get(model);
        Assert.Equal(expected, value is decimal number ? number.ToString(CultureInfo.InvariantCulture) : value);

        property.Set(model, null);
        var isValueType = type is "bool" or "int" or "double" or "float" or "decimal";
        Assert.Equal(isValueType ? Activator.CreateInstance(property.Type) : null, property.Get(model));
    }

    /// <summary>A date has the value that Glass Mapper gives: a UTC date in the time of the server.</summary>
    [Theory]
    [InlineData("DateTime", "Datetime", "20261230T120000Z", "2026-12-30T06:00:00")]
    [InlineData("DateTime", "Datetime", "20261230T120000:638712000000000000Z", "2026-12-30T06:00:00")]
    [InlineData("DateTime", "Date", "20261230T000000", "2026-12-30T00:00:00")]
    [InlineData("DateTime", "Datetime", "", "0001-01-01T00:00:00")]
    [InlineData("DateTime?", "Datetime", "20261230T120000Z", "2026-12-30T06:00:00")]
    [InlineData("DateTime?", "date", "20261230T000000", "2026-12-30T00:00:00")]
    [InlineData("DateTime?", "Datetime", "", null)]
    public void Date(string type, string fieldType, string text, string? expected)
    {
        var property = Compile(type, fieldType);
        var model = property.Create(new ItemTemplateField("F", "My Field", text, "DateField"));

        var value = (DateTime?)property.Get(model);

        Assert.Equal(expected, value?.ToString("s", CultureInfo.InvariantCulture));
        Assert.NotEqual(DateTimeKind.Utc, value?.Kind);
        var set = new DateTime(2000, 1, 2);
        property.Set(model, set);
        Assert.Equal(set, property.Get(model));
    }

    /// <summary>The names and values can be changed, as those of Glass Mapper.</summary>
    [Fact]
    public void NameValueCollection_RemembersChanges()
    {
        var property = Compile("NameValueCollection", "Name Value List");
        var model = property.Create(new ItemTemplateField("F", "My Field", "a=1&b=x%20y", "TextField"));

        var values = Assert.IsType<NameValueCollection>(property.Get(model));
        values["c"] = "3";

        Assert.Equal("x y", values["b"]);
        Assert.Same(values, property.Get(model));
    }

    /// <summary>A reference gives the class, for the class and for its interface.</summary>
    [Theory]
    [InlineData("Style", "Droplink")]
    [InlineData("IStyle", "Droptree")]
    [InlineData("IStyle", "Grouped Droplink")]
    public void Reference(string type, string fieldType)
    {
        var property = Compile(type, fieldType);
        var model = property.Create(new ItemTemplateField("F", "My Field", "t", "LookupField", targetId: "t", targetItem: MakeItem("t")));

        Assert.Equal("t", Assert.IsAssignableFrom<ExtendedItem>(property.Get(model)).Id);
        Assert.Equal("Style", property.Get(model)!.GetType().Name);
        Assert.Same(property.Get(model), property.Get(model));
        Assert.Null(property.Get(property.Create(null)));
    }

    /// <summary>A list has the items in their order, and every read gives the same list.</summary>
    [Theory]
    [InlineData("IEnumerable<Style>", false)]
    [InlineData("IEnumerable<IStyle>", false)]
    [InlineData("IReadOnlyList<Style>", false)]
    [InlineData("IReadOnlyList<IStyle>", false)]
    [InlineData("IReadOnlyCollection<IStyle>", false)]
    [InlineData("List<Style>", true)]
    [InlineData("List<IStyle>", true)]
    [InlineData("IList<Style>", true)]
    [InlineData("IList<IStyle>", true)]
    [InlineData("ICollection<IStyle>", true)]
    [InlineData("Style[]", false)]
    [InlineData("IStyle[]", false)]
    public void List(string type, bool canGrow)
    {
        var property = Compile(type, "Treelist");
        var model = property.Create(new ItemTemplateField(
            "F", "My Field", "a|b", "MultilistField", targetIds: ["a", "b"], targetItems: [MakeItem("a"), MakeItem("b")]));

        var list = Assert.IsAssignableFrom<System.Collections.IEnumerable>(property.Get(model));
        Assert.Equal(["a", "b"], list.Cast<ExtendedItem>().Select(item => item.Id));
        Assert.Same(list, property.Get(model));
        Assert.Empty((System.Collections.IEnumerable)property.Get(property.Create(null))!);
        if (canGrow)
        {
            ((System.Collections.IList)list).Add(list.Cast<object>().First());
            Assert.Equal(3, ((System.Collections.IEnumerable)property.Get(model)!).Cast<object>().Count());
        }
    }

    /// <summary>A property without a setter stays without one.</summary>
    [Theory]
    [InlineData("string", "Single-Line Text")]
    [InlineData("List<IStyle>", "Multilist")]
    public void WithoutSetter(string type, string fieldType)
        => Assert.False(Compile(type, fieldType, setter: null).Info.CanWrite);

    /// <summary>The setter keeps its accessibility.</summary>
    [Fact]
    public void PrivateSetter()
        => Assert.True(Compile("string", "Single-Line Text", "private set").Info.SetMethod!.IsPrivate);

    /// <summary>The stored text of a rich text field is not the text with resolved links.</summary>
    [Fact]
    public void RichTextRaw_ReadsTheStoredText()
        => Assert.EndsWith(".RawValue", Read("string", "Rich Text", readsStoredText: true).Expression);

    /// <summary>What cannot be read gives a reason.</summary>
    [Theory]
    [InlineData("bool", "Single-Line Text", "does not fit")]
    [InlineData("int", "Droplink", "does not fit")]
    [InlineData("decimal", "Checkbox", "does not fit")]
    [InlineData("NameValueCollection", "Multilist", "does not fit")]
    [InlineData("IStyle", "Droplist", "does not fit")]
    [InlineData("IStyle", "Multilist", "does not fit")]
    [InlineData("List<IStyle>", "Droplink", "does not fit")]
    [InlineData("string", "", "no type")]
    [InlineData("DateTime", "Single-Line Text", "does not fit")]
    [InlineData("DateTime?", "Checkbox", "does not fit")]
    public void Blocked(string type, string fieldType, string reason) => Assert.Contains(reason, Read(type, fieldType).Problem);

    /// <summary>A type that Axlis.ORM has no form for comes from Glass Mapper.</summary>
    [Theory]
    [InlineData("Guid", "Droplink")]
    [InlineData("Guid?", "Droplink")]
    [InlineData("Tone", "Droplist")]
    [InlineData("long", "Integer")]
    [InlineData("object", "General Link")]
    [InlineData("System.Text.StringBuilder", "Image")]
    [InlineData("Dictionary<string, string>", "Name Value List")]
    [InlineData("HashSet<Style>", "Multilist")]
    [InlineData("IEnumerable<string>", "Multilist")]
    [InlineData("string[]", "Multilist")]
    [InlineData("List<Guid>", "Multilist")]
    public void FromGlassMapper(string type, string fieldType)
    {
        Assert.Equal($"GlassBridge.Read<{type}>(this)", Read(type, fieldType).Expression);

        var property = Compile(type, fieldType);
        var model = property.Create(null);
        var value = property.Get(model);

        if (type == "System.Text.StringBuilder")
        {
            Assert.Same(value, property.Get(model));
        }

        Assert.False(Compile(type, fieldType, setter: null).Info.CanWrite);
    }

    private static Item MakeItem(string id) => new(id, "/" + id, id, null, 1, false, null, null, null, null);

    private static FieldReader Read(string type, string fieldType, bool readsStoredText = false)
    {
        var tree = Parse($"{Usings}\n{Models}\npublic abstract class Old {{ public abstract {type} P {{ get; }} }}");
        var compilation = MakeCompilation(tree);
        var property = tree.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>().Single();
        var symbol = compilation.GetSemanticModel(tree).GetDeclaredSymbol(property)!;
        Assert.NotEqual(TypeKind.Error, symbol.Type.TypeKind);
        var field = new CatalogField
        {
            Id = Guid.NewGuid(), Name = "My Field", Type = fieldType, Section = "Content", Shared = false, Unversioned = false,
        };
        return FieldReader.Create(symbol.Type, field, readsStoredText, new Names(compilation), type);
    }

    private static CompiledProperty Compile(string type, string fieldType, string? setter = "set")
    {
        var reader = Read(type, fieldType);
        Assert.Null(reader.Problem);
        var body = PropertyBody.Write(type, reader, setter, "    ", "    ", "\n");
        var code = $"{Usings}\n{Models}\npublic class New : ExtendedItem\n{{\n    public virtual {type} P{body}\n}}\n";
        using var stream = new MemoryStream();
        var result = MakeCompilation(Parse(code)).Emit(stream);
        // A newer runtime has newer assemblies than the ones Axlis.ORM.Core names (CS1701).
        var problems = result.Diagnostics
            .Where(found => found.Severity >= DiagnosticSeverity.Warning && found.Id is not ("CS1701" or "CS1702"))
            .ToList();
        Assert.True(problems.Count == 0, string.Join('\n', problems) + "\n" + code);
        return new CompiledProperty(Assembly.Load(stream.ToArray()).GetType("New")!.GetProperty("P")!);
    }

    private static SyntaxTree Parse(string code) => CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp7_3));

    private static CSharpCompilation MakeCompilation(SyntaxTree tree) => CSharpCompilation.Create(
        "Converted" + Guid.NewGuid().ToString("N"),
        [tree],
        [
            .. PlatformReferences.All,
            MetadataReference.CreateFromFile(typeof(ExtendedItem).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Axlis.ORM.IExtendedItem).Assembly.Location),
        ],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private sealed record CompiledProperty(PropertyInfo Info)
    {
        public Type Type => Info.PropertyType;

        public object Create(ItemTemplateField? field)
        {
            var model = (ExtendedItem)Activator.CreateInstance(Info.DeclaringType!)!;
            model.SetInnerItem(new Item("i", "/i", "i", null, 1, false, null, null, field == null ? [] : [field], null));
            return model;
        }

        public object? Get(object model) => Info.GetValue(model);

        public void Set(object model, object? value) => Info.SetValue(model, value);
    }

    private sealed class Names(CSharpCompilation compilation) : ITypeNames
    {
        public INamedTypeSymbol? FindClass(ITypeSymbol type, out string? problem)
        {
            problem = null;
            return type.Name is "Style" or "IStyle" ? compilation.GetTypeByMetadataName("Style") : null;
        }

        public string Write(ITypeSymbol type) => type.Name;

        public string WriteFieldClass(string name) => name;

        public string WriteBridge() => "GlassBridge";
    }
}
