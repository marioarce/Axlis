using System;
using System.Collections.Generic;
using Glass.Mapper.Sc.Configuration.Attributes;
using Glass.Mapper.Sc.Fields;
using SampleSite.Packages;

namespace SampleSite.Models
{
    [SitecoreType(TemplateId = "{11111111-1111-1111-1111-111111111111}", AutoMap = true)]
    public class Banner : ContentBase
    {
        [SitecoreField("Title")]
        public virtual string Title { get; set; }

        public virtual String Subtitle { get; set; }

        public virtual DateTime? Start { get; set; }

        public virtual Image Picture { get; set; }

        public virtual IEnumerable<CallToAction> Links { get; set; }

        public virtual CallToAction MainLink { get; set; }

        // The class of this type is in a package that the scan does not have.
        public virtual ExternalValue External { get; set; }

        [SitecoreIgnore]
        public string CssClass { get; set; }

        public bool HasLinks => Links != null;

        public string GetHeading()
        {
            return Title + Subtitle;
        }
    }

    // Found through the property types of Banner.
    public class CallToAction
    {
        public virtual Link Target { get; set; }
    }

    // Found as the base class of Banner.
    public abstract class ContentBase
    {
        public virtual Guid Id { get; set; }
    }

    // Not a model.
    public class Helper
    {
        public string Name { get; set; }
    }
}
