using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

namespace SampleSite.Models.Converted;

[SitecoreTemplate("{33333333-3333-3333-3333-333333333333}")]
public class Teaser : ExtendedItem
{
    [SitecoreField("Title")]
    public string Title => GetField<TextField>("Title");

    public string Theme
    {
        get => TryGetOverride(out string value) ? value : GetField<TextField>("Theme");
        set => SetOverride(value);
    }

    public bool HasTitle => Title != null;
}
