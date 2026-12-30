using System.Collections.Generic;
using Glass.Mapper.Sc;

namespace SampleSite.Site
{
    public interface IContentRepository
    {
        T Get<T>(string path) where T : class;
    }

    public class ContentRepository : IContentRepository
    {
        private readonly ISitecoreService _service;

        public ContentRepository(ISitecoreService service)
        {
            _service = service;
        }

        public T Get<T>(string path) where T : class
        {
            return _service.GetItem<T>(path);
        }

        // Nobody calls this, so the models are not known.
        public IEnumerable<TModel> GetAll<TModel>(string query) where TModel : class
        {
            return _service.GetItems<TModel>(query);
        }

        public object GetSettings()
        {
            return _service.GetItem<SiteSettings>("/settings");
        }
    }
}
