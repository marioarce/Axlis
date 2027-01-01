using Glass.Mapper.Sc.Maps;

namespace SampleSite.Models
{
    // Found through GetDataSourceItem<IPromo>().
    public interface IPromo : IHasTitle
    {
        int Columns { get; set; }
    }

    // Found as a base of IPromo.
    public interface IHasTitle
    {
        string Title { get; set; }
    }

    // Glass Mapper cannot create this class and may never see it, so it is unclear.
    public class PromoCopy : IPromo
    {
        public int Columns { get; set; }
        public PromoCopy(int columns) => Columns = columns;
        public string Title { get; set; }
    }

    // Found through the repository, which passes its type parameter to Glass Mapper.
    public class Footer
    {
        public virtual string Text { get; set; }
    }

    // Found through its map.
    public class Header
    {
        public virtual string Text { get; set; }
    }

    public class HeaderMap : SitecoreGlassMap<Header>
    {
        public override void Configure()
        {
            Map(x => x.AutoMap());
        }
    }
}
