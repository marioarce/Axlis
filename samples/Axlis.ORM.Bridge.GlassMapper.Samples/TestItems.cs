using Sitecore;
using Sitecore.Configuration;
using Sitecore.Data;
using Sitecore.Data.Items;
using Sitecore.Data.Managers;
using Sitecore.Globalization;
using Sitecore.Publishing;
using Sitecore.SecurityModel;

namespace Axlis.ORM.Bridge.GlassMapper.Samples;

/// <summary>
/// Creates, publishes and deletes the test items. It touches only folders with the name <c>AxlisGlassBridge</c>: in
/// <c>/sitecore/templates/User Defined</c>, <c>/sitecore/media library</c> and <c>/sitecore/content</c>.
/// </summary>
internal static class TestItems
{
    public const string FilledTitle = "Filled title";

    private const string FolderName = "AxlisGlassBridge";
    private const string TemplateParent = "/sitecore/templates/User Defined";
    private const string ContentParent = "/sitecore/content";
    private const string MediaParent = "/sitecore/media library";

    // Standard templates of Sitecore.
    private const string LayoutTemplate = "{3A45A723-64EE-4919-9D41-02FD40FD1466}";
    private const string ControllerRenderingTemplate = "{2A3E91A0-7987-44B5-AB34-35C2D9DE83B9}";
    private const string DefaultDevice = "{FE5D7FDF-89C0-4D99-9AA3-B5FBD009C9F3}";

    public static Database Master => Factory.GetDatabase("master");

    public static Database Web => Factory.GetDatabase("web");

    public static Language English => Language.Parse("en");

    public static bool Exist => Get(Ids.ContentFolder) != null;

    public static Item? Get(string id) => Master.GetItem(new ID(id), English);

    /// <summary>Creates the items again, so that every run starts with the same ones.</summary>
    public static void Create()
    {
        using (new SecurityDisabler())
        using (new LanguageSwitcher(English))
        {
            foreach (var (parent, id) in new[]
            {
                (TemplateParent, Ids.TemplateFolder), (MediaParent, Ids.MediaFolder), (ContentParent, Ids.ContentFolder),
            })
            {
                if (Master.GetItem($"{parent}/{FolderName}") is { } existing && existing.ID != new ID(id))
                {
                    throw new InvalidOperationException($"{existing.Paths.FullPath} is not from this page. Nothing was changed.");
                }
            }

            Delete();
            var templates = Add(FolderName, TemplateIDs.TemplateFolder, Master.GetItem(TemplateParent), Ids.TemplateFolder);
            AddTemplate(templates, "Style", Ids.StyleTemplate, ("Value", "Single-Line Text"));
            AddTemplate(templates, "Slide", Ids.SlideTemplate, ("Heading", "Single-Line Text"), ("IsActive", "Checkbox"));
            AddTemplate(
                templates,
                "Banner",
                Ids.BannerTemplate,
                ("Title", "Single-Line Text"),
                ("Body", "Rich Text"),
                ("IsActive", "Checkbox"),
                ("Style", "Droplink"),
                ("Slides", "Multilist"),
                ("Date", "Datetime"),
                ("OptionalDate", "Datetime"),
                ("Image", "Image"),
                ("Link", "General Link"),
                ("File", "File"));

            // Without content. Only their addresses and texts are compared.
            var media = Add(FolderName, TemplateIDs.MediaFolder, Master.GetItem(MediaParent), Ids.MediaFolder);
            Set(Add("Image", TemplateIDs.UnversionedImage, media, Ids.Image), ("Alt", "Alternative text"), ("Extension", "jpg"));
            Set(Add("File", TemplateIDs.UnversionedFile, media, Ids.File), ("Extension", "pdf"));

            var content = Add(FolderName, TemplateIDs.Folder, Master.GetItem(ContentParent), Ids.ContentFolder);
            Set(Add("Style", new ID(Ids.StyleTemplate), content, Ids.Style), ("Value", "dark"));
            Set(Add("Slide 1", new ID(Ids.SlideTemplate), content, Ids.Slide1), ("Heading", "First <slide> & more"), ("IsActive", "1"));
            Set(Add("Slide 2", new ID(Ids.SlideTemplate), content, Ids.Slide2), ("Heading", "Second slide"));
            Add("Without a version", TemplateIDs.Folder, content, Ids.WithoutVersion).Versions.RemoveAll(false);
            foreach (var (name, id) in new[]
            {
                ("Filled banner", Ids.FilledBanner), ("Saved before", Ids.SavedBefore), ("Saved after", Ids.SavedAfter),
            })
            {
                Set(
                    Add(name, new ID(Ids.BannerTemplate), content, id),
                    ("Title", FilledTitle),
                    ("Body", $"<p>Text with <a href=\"~/link.aspx?_id={new ID(Ids.Slide1).ToShortID()}&amp;_z=z\">a link</a></p>"),
                    ("IsActive", "1"),
                    ("Style", Ids.Style),
                    ("Slides", $"{Ids.Slide1}|{Ids.Slide2}"),
                    ("Date", "20261230T120000Z"),
                    ("OptionalDate", "20260701T230000Z"),
                    ("Image", $"<image mediaid=\"{Ids.Image}\" alt=\"An image\" width=\"320\" height=\"200\" />"),
                    ("Link", $"<link linktype=\"internal\" text=\"A link\" id=\"{Ids.Slide1}\" target=\"_blank\" querystring=\"a=1\" />"),
                    ("File", $"<file mediaid=\"{Ids.File}\" />"));
            }

            Add("Empty banner", new ID(Ids.BannerTemplate), content, Ids.EmptyBanner);
            Set(
                Add("Banner with dates without a zone", new ID(Ids.BannerTemplate), content, Ids.LocalDateBanner),
                ("Date", "20261230T120000"),
                ("OptionalDate", "20260701T000000"));

            // The layout and the renderings are in the same folder, so that one delete removes everything.
            Set(Add("Layout", new ID(LayoutTemplate), content, Ids.Layout), ("Path", "/Views/AxlisGlassBridge/Layout.cshtml"));
            AddPage(content, "Before", Ids.BeforeRendering, Ids.BeforePage, typeof(AxlisBridgeBeforeController));
            AddPage(content, "After", Ids.AfterRendering, Ids.AfterPage, typeof(AxlisBridgeAfterController));
        }
    }

    /// <summary>Deletes the items in both databases. Deleted items go to the recycle bin.</summary>
    public static void Delete()
    {
        using (new SecurityDisabler())
        {
            foreach (var database in new[] { Web, Master })
            {
                // The content first, because it uses the others.
                foreach (var id in new[] { Ids.ContentFolder, Ids.MediaFolder, Ids.TemplateFolder })
                {
                    if (database?.GetItem(new ID(id)) is { Name: FolderName } item)
                    {
                        item.Recycle();
                    }
                }
            }
        }
    }

    /// <summary>Publishes a test folder and waits for it.</summary>
    public static void Publish(string id)
    {
        using (new SecurityDisabler())
        {
            var handle = PublishManager.PublishItem(Get(id), [Web], [English], deep: true, compareRevisions: false);
            for (var waited = 0; waited < 60_000; waited += 200)
            {
                if (PublishManager.GetStatus(handle) is not { IsDone: false } status)
                {
                    return;
                }

                if (status.Failed)
                {
                    break;
                }

                Thread.Sleep(200);
            }

            throw new InvalidOperationException("The publish failed or took more than a minute.");
        }
    }

    public static void Set(Item item, params (string Field, string Value)[] values)
    {
        using (new SecurityDisabler())
        using (new EditContext(item))
        {
            foreach (var (field, value) in values)
            {
                if (item.Fields[field] == null)
                {
                    throw new InvalidOperationException($"{item.Paths.FullPath} has no field {field}.");
                }

                item[field] = value;
            }
        }
    }

    private static Item Add(string name, ID template, Item parent, string id)
    {
        var item = ItemManager.AddFromTemplate(name, template, parent, new ID(id))
            ?? throw new InvalidOperationException($"Could not create {parent.Paths.FullPath}/{name}.");
        return item.Versions.Count > 0 ? item : item.Versions.AddVersion();
    }

    private static void AddTemplate(Item folder, string name, string id, params (string Name, string Type)[] fields)
    {
        var template = Add(name, TemplateIDs.Template, folder, id);
        using (new EditContext(template))
        {
            template[FieldIDs.BaseTemplate] = TemplateIDs.StandardTemplate.ToString();
        }

        var section = Add("Data", TemplateIDs.TemplateSection, template, ID.NewID.ToString());
        foreach (var field in fields)
        {
            Set(Add(field.Name, TemplateIDs.TemplateField, section, ID.NewID.ToString()), ("Type", field.Type));
        }
    }

    private static void AddPage(Item folder, string name, string renderingId, string pageId, Type controller)
    {
        Set(
            Add($"{name} rendering", new ID(ControllerRenderingTemplate), folder, renderingId),
            ("Controller", $"{controller.FullName}, {controller.Assembly.GetName().Name}"),
            ("Controller Action", "Index"));

        var page = Add($"{name} page", TemplateIDs.Folder, folder, pageId);
        using (new EditContext(page))
        {
            page[FieldIDs.LayoutField] = $"<r><d id=\"{DefaultDevice}\" l=\"{Ids.Layout}\">"
                + $"<r id=\"{renderingId}\" ph=\"axlisglassbridge\" ds=\"{Ids.FilledBanner}\" uid=\"{ID.NewID}\" /></d></r>";
        }
    }
}
