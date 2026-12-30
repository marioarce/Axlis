namespace SampleSite.Models
{
    // Found through the view Glass/Quote.cshtml, which inherits from GlassView.
    public class Quote
    {
        public virtual string Text { get; set; }
    }

    // Found through the view Glass/Gallery.cshtml. The web.config there makes every view a GlassView.
    public class Gallery
    {
        public virtual string Caption { get; set; }
    }

    // The view Plain/Card.cshtml has it as its model, and its base is a model.
    public interface ICard : IHasTitle
    {
        string Icon { get; set; }
    }

    // Only a controller creates this, so the scan cannot know whether it is a model.
    public class SearchViewModel
    {
        public string Query { get; set; }
    }
}
