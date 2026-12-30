using System.Linq;
using System.Web.Mvc;
using Glass.Mapper.Sc.Web.Mvc;
using SampleSite.Models;
using Synthesis;
using SampleSite.Models.Articles;

namespace SampleSite.Site
{
    public class PromoController : GlassController
    {
        private readonly IContentRepository _repository;

        public PromoController(IContentRepository repository)
        {
            _repository = repository;
        }

        public ActionResult Promo()
        {
            // The lambda has types that are not known here.
            var promo = MvcContext.GetDataSourceItem<IPromo>(x => x.InferType());
            var again = MvcContext?.GetDataSourceItem<IPromo>();
            ViewBag.Title = GlassHtml.Editable(promo, x => x.Title);
            return View(promo);
        }

        public ActionResult Footer()
        {
            return View(_repository.Get<Footer>("/footer"));
        }

        public ActionResult Article()
        {
            var article = Sitecore.Context.Item.As<IArticleItem>();
            var others = Sitecore.Context.Item.Children.AsStronglyTypedCollectionOf<IArticleItem>().ToList();
            return View(article);
        }
    }
}
