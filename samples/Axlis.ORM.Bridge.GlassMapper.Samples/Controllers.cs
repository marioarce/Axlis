using System.Web.Mvc;
using Glass.Mapper.Sc;
using Glass.Mapper.Sc.Web.Mvc;

namespace Axlis.ORM.Bridge.GlassMapper.Samples;

/// <summary>A controller as in a project with Glass Mapper. It is the same for both versions of the class.</summary>
public abstract class BannerController<T>(string view) : Controller
    where T : class
{
    private readonly MvcContext _context = new(new SitecoreService(Sitecore.Context.Database));

    public ActionResult Index() => View($"~/Views/AxlisGlassBridge/{view}.cshtml", _context.GetDataSourceItem<T>());
}

public class AxlisBridgeBeforeController() : BannerController<Before.Banner>("Before");

public class AxlisBridgeAfterController() : BannerController<After.Banner>("After");
