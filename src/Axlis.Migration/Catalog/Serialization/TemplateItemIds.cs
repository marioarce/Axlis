namespace Axlis.Migration.Catalog.Serialization;

/// <summary>The IDs of the Sitecore items that describe templates. They are the same in every Sitecore.</summary>
internal static class TemplateItemIds
{
    public static readonly Guid Template = new("ab86861a-6030-46c5-b394-e8f99e8b87db");
    public static readonly Guid Section = new("e269fbb5-3750-427a-9149-7aa950b49301");
    public static readonly Guid Field = new("455a3e98-a627-4b40-8035-e683a0331ac7");

    public static readonly Guid BaseTemplates = new("12c33f3f-86c5-43a5-aeb4-5598cec45116");
    public static readonly Guid Type = new("ab162cc0-dc80-4abf-8871-998ee5d7ba32");
    public static readonly Guid Shared = new("be351a73-fcb0-4213-93fa-c302d8ab4f51");
    public static readonly Guid Unversioned = new("39847666-389d-409b-95bd-f2016f11eed5");

    public static bool IsPartOfTemplate(Guid templateId)
        => templateId == Template || templateId == Section || templateId == Field;
}
