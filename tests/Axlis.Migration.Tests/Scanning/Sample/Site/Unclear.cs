namespace SampleSite.Site
{
    // No using directive says where the attribute comes from.
    [SitecoreType(AutoMap = true)]
    public class Mystery
    {
        public virtual string Title { get; set; }

        public void Render()
        {
            var item = Find().GetDataSourceItem<Mystery>();
            var other = Find().GetItem<Mystery>();
        }
    }
}
