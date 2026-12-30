namespace SampleSite.Models.Articles
{
    [global::Synthesis.Synchronization.RepresentsSitecoreTemplateAttribute("{22222222-2222-2222-2222-222222222222}", "")]
    [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Synthesis", "9.1")]
    public partial interface IArticleItem : global::Synthesis.IStandardTemplateItem
    {
        global::Synthesis.FieldTypes.Interfaces.ITextField Heading { get; }
    }

    [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Synthesis", "9.1")]
    public partial class Article : global::Synthesis.StandardTemplateItem, global::SampleSite.Models.Articles.IArticleItem
    {
        private global::Synthesis.FieldTypes.TextField _heading;

        public Article(global::Sitecore.Data.Items.Item innerItem) : base(innerItem)
        {
            Check();
        }

        public global::Synthesis.FieldTypes.Interfaces.ITextField Heading
        {
            get { return _heading ?? (_heading = new global::Synthesis.FieldTypes.TextField(null, null)); }
        }
    }
}
