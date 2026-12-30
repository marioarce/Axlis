namespace SampleSite.Models.Articles
{
    public partial class Article
    {
        public string ShortHeading
        {
            get { return Heading.RawValue.Substring(0, 10); }
        }
    }
}
