using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;
using SitecoreTypeAttribute = Glass.Mapper.Sc.Configuration.Attributes.SitecoreTypeAttribute;

namespace Axlis.ORM.Bridge.GlassMapper.Tests;

/// <summary>Template IDs of the models.</summary>
internal static class Templates
{
    public const string Page = "{11111111-1111-1111-1111-111111111111}";
    public const string Article = "{22222222-2222-2222-2222-222222222222}";
    public const string Shared = "{33333333-3333-3333-3333-333333333333}";
    public const string Interface = "{44444444-4444-4444-4444-444444444444}";
    public const string Unknown = "{99999999-9999-9999-9999-999999999999}";
}

public interface IPage
{
    string? Title { get; }
}

/// <summary>An interface with a Glass Mapper configuration and the template of a converted class.</summary>
[SitecoreType(TemplateId = Templates.Article)]
public interface IArticle : IPage
{
}

/// <summary>An interface with a template that no converted class has.</summary>
[SitecoreType(TemplateId = Templates.Interface)]
public interface IOnlyGlass
{
}

[SitecoreTemplate(Templates.Page)]
public class Page : ExtendedItem, IPage
{
    [SitecoreField("Page Title", FieldId = "{AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA}")]
    public virtual string? Title
    {
        get => TryGetOverride(out string? value) ? value : GetField<TextField>("Page Title").Value;
        set => SetOverride(value);
    }

    [SitecoreField("Active")]
    public bool IsActive => GetField<BooleanField>("Active").Value;

    [SitecoreField("Summary")]
    public TextField Summary => GetField<TextField>("Summary");

    /// <summary>No field, so it is not configured.</summary>
    public string Label => "label";
}

[SitecoreTemplate(Templates.Article)]
public class Article : Page, IArticle
{
    /// <summary>Overrides without an attribute of its own.</summary>
    public override string? Title => base.Title;

    [SitecoreField("Parent Page")]
    public IPage? ParentPage => null;

    [SitecoreField("Pages")]
    public IEnumerable<Page> Pages => [];
}

[SitecoreTemplate(Templates.Shared)]
public class SharedB : Page
{
}

[SitecoreTemplate(Templates.Shared)]
public class SharedA : Page
{
    /// <summary>Hides the property of the base class and is no field.</summary>
    public new string Summary => string.Empty;
}

[SitecoreTemplate("not an id")]
public class WrongIds : ExtendedItem
{
    [SitecoreField("Text", FieldId = "not an id either")]
    public string? Text => GetField<TextField>("Text").Value;
}

/// <summary>A converted class that still has its old attribute.</summary>
[SitecoreType(TemplateId = Templates.Page, AutoMap = false)]
public class LeftAttribute : ExtendedItem
{
    [SitecoreField("Text")]
    public string? Text => GetField<TextField>("Text").Value;
}

public abstract class AbstractPage : ExtendedItem
{
}

public class GenericPage<T> : ExtendedItem
{
}

public class NeedsParameter(string value) : ExtendedItem
{
    public string Value { get; } = value;
}

public class NotConverted
{
    public virtual string? Title { get; set; }
}
