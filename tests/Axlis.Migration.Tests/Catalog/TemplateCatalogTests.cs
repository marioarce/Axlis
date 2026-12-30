using Axlis.Migration.Catalog;
using static Axlis.Migration.Tests.Catalog.Samples;

namespace Axlis.Migration.Tests.Catalog;

/// <summary>Tests for <see cref="TemplateCatalog"/>.</summary>
public class TemplateCatalogTests
{
    /// <summary>Two templates with one ID are rejected, and the error names both.</summary>
    [Fact]
    public void Constructor_RejectsADuplicateTemplateId()
    {
        var exception = Assert.Throws<CatalogFormatException>(
            () => new TemplateCatalog([Template(1, "Banner"), Template(1, "Teaser")]));

        Assert.Contains(Id(1).ToString(), exception.Message, StringComparison.Ordinal);
        Assert.Contains("Sample/Banner", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Sample/Teaser", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Two fields with one ID are rejected, in one template or in two.</summary>
    [Fact]
    public void Constructor_RejectsADuplicateFieldId()
    {
        var inTwo = Assert.Throws<CatalogFormatException>(() => new TemplateCatalog(
            [Template(1, "Banner", null, Field(11, "Title")), Template(2, "Teaser", null, Field(11, "Text"))]));
        Assert.Throws<CatalogFormatException>(() => new TemplateCatalog(
            [Template(1, "Banner", null, Field(11, "Title"), Field(11, "Text"))]));

        Assert.Contains(Id(11).ToString(), inTwo.Message, StringComparison.Ordinal);
        Assert.Contains("Sample/Banner", inTwo.Message, StringComparison.Ordinal);
        Assert.Contains("Sample/Teaser", inTwo.Message, StringComparison.Ordinal);
    }

    /// <summary>A template or field without a name or an ID is rejected.</summary>
    [Fact]
    public void Constructor_RejectsMissingValues()
    {
        Assert.Throws<CatalogFormatException>(() => new TemplateCatalog([Template(1, " ")]));
        Assert.Throws<CatalogFormatException>(() => new TemplateCatalog([Template(0, "Banner")]));
        Assert.Throws<CatalogFormatException>(() => new TemplateCatalog([Template(1, "Banner", null, Field(0, "Title"))]));
        Assert.Throws<CatalogFormatException>(() => new TemplateCatalog([Template(1, "Banner", null, Field(11, "Title", ""))]));
    }

    /// <summary>A change to the lists of the input does not reach the catalog.</summary>
    [Fact]
    public void Constructor_CopiesTheInput()
    {
        CatalogField[] fields = [Field(11, "Title")];
        var catalog = new TemplateCatalog([Template(1, "Banner", null, fields)]);

        fields[0] = Field(12, "Changed");

        Assert.Equal("Title", catalog.FindTemplate(Id(1))!.Fields[0].Name);
    }

    /// <summary>Own fields come first, then each base template with its own base templates, in order.</summary>
    [Fact]
    public void GetAllFields_ReturnsInheritedFieldsOnce()
    {
        var catalog = new TemplateCatalog(
        [
            Template(1, "Banner", [Id(2), Id(3)], Field(11, "Title")),
            Template(2, "Linked", [Id(4)], Field(12, "Link")),
            Template(3, "Styled", [Id(4)], Field(13, "Style")),
            Template(4, "Base", null, Field(14, "Notes")),
        ]);

        Assert.Equal(["Title", "Link", "Notes", "Style"], catalog.GetAllFields(Id(1)).Select(field => field.Name));
    }

    /// <summary>Circular base templates, and a template that is its own base, end.</summary>
    [Fact]
    public void GetAllFields_EndsOnCircularBaseTemplates()
    {
        var catalog = new TemplateCatalog(
        [
            Template(1, "A", [Id(1), Id(2)], Field(11, "One")),
            Template(2, "B", [Id(1)], Field(12, "Two")),
        ]);

        Assert.Equal(["One", "Two"], catalog.GetAllFields(Id(1)).Select(field => field.Name));
        Assert.Equal(["Two", "One"], catalog.GetAllFields(Id(2)).Select(field => field.Name));
    }

    /// <summary>Base templates that are not in the catalog are reported, also when they are inherited.</summary>
    [Fact]
    public void GetMissingBaseTemplateIds_ReturnsDirectAndInheritedIds()
    {
        var catalog = new TemplateCatalog(
            [Template(1, "Banner", [Id(8), Id(2)], Field(11, "Title")), Template(2, "Base", [Id(9), Id(8)])]);

        Assert.Equal([Id(8), Id(9)], catalog.GetMissingBaseTemplateIds(Id(1)));
        Assert.Equal(["Title"], catalog.GetAllFields(Id(1)).Select(field => field.Name));
    }

    /// <summary>An unknown template is not the same as a template without fields.</summary>
    [Fact]
    public void UnknownTemplate_IsNullOrAnError()
    {
        var catalog = new TemplateCatalog([]);

        Assert.Null(catalog.FindTemplate(Id(1)));
        Assert.Throws<ArgumentException>(() => catalog.GetAllFields(Id(1)));
        Assert.Throws<ArgumentException>(() => catalog.GetMissingBaseTemplateIds(Id(1)));
    }
}
