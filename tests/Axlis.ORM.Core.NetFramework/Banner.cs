using System.Collections.Specialized;
using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

namespace Axlis.ORM.Core.NetFramework;

/// <summary>A model class as a .NET Framework 4.8 project would write it.</summary>
[SitecoreTemplate("{11111111-1111-1111-1111-111111111111}")]
public class Banner : ExtendedItem
{
    public Banner() { }

    public Banner(Item item) : base(item) { }

    [SitecoreField("Title")]
    public TextField Title => GetField<TextField>("Title");

    [SitecoreField("IsActive")]
    public BooleanField IsActive => GetField<BooleanField>("IsActive");

    [SitecoreField("Image")]
    public ImageField Image => GetField<ImageField>("Image");

    [SitecoreField("Link")]
    public HyperlinkField Link => GetField<HyperlinkField>("Link");

    [SitecoreField("Links")]
    public IReadOnlyList<Banner> Links => GetField<MultilistField>("Links").As<Banner>();

    [SitecoreField("Heading", FieldId = "{44444444-4444-4444-4444-444444444444}")]
    public string? Heading
    {
        get => TryGetOverride(out string? value) ? value : GetField<TextField>("Heading");
        set => SetOverride(value);
    }

    [SitecoreField("IsNew")]
    public bool IsNew => GetField<BooleanField>("IsNew");

    [SitecoreField("Columns")]
    public int Columns => GetField<IntegerField>("Columns");

    [SitecoreField("Price")]
    public decimal? Price => GetField<NumberField>("Price");

    [SitecoreField("StartDate")]
    public DateTime StartDate => GetField<DateField>("StartDate");

    [SitecoreField("Parameters")]
    public NameValueCollection Parameters => GetField<NameValueListField>("Parameters");

    /// <summary>Builds an item without the GraphQL types, as a source based on the Sitecore API would.</summary>
    public static Banner Create(string title) => new(new Item(
        id: "22222222-2222-2222-2222-222222222222",
        path: "/sitecore/content/Banner",
        name: "Banner",
        displayName: null,
        version: 1,
        hasChildren: false,
        itemTemplate: new ItemTemplate("11111111-1111-1111-1111-111111111111", "Banner"),
        parent: null,
        fields: [new ItemTemplateField("33333333-3333-3333-3333-333333333333", "Title", title, "TextField")],
        children: null));
}
