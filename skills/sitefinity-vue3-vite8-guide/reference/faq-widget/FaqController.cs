using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using Telerik.Sitefinity.Mvc;
using Telerik.Sitefinity.Frontend.Mvc.Infrastructure.Controllers.Attributes;
using Progress.Sitefinity.Renderer.Designers;
using Progress.Sitefinity.Renderer.Designers.Attributes;
using Telerik.Sitefinity.Modules.Pages.PropertyPersisters;
using YourApp.Controls.Mvc.Models.Vue3;

namespace YourApp.Controls.Mvc.Controllers
{
    // ── Sub-item model for the FAQ list ──────────────────────────
    public class FaqItem
    {
        [DisplayName("Question")]
        public string Question { get; set; }

        [ContentSection(1)]
        [DisplayName("Answer")]
        [DataType(customDataType: KnownFieldTypes.Html)]
        public string Answer { get; set; }
    }

    // ── The widget controller ───────────────────────────────────
    [EnhanceViewEnginesAttribute]
    [ControllerToolboxItem(
        Name = "Faq_MVC",
        Title = "FAQ",
        SectionName = "Custom Widgets",
        CssClass = "sfListitemsIcn sfMvcIcn"  // specific icon first, then sfMvcIcn (the blue MVC badge); sfMvcIcn alone = blank tile
    )]
    public class FaqController : Vue3Controller
    {
        // Show "Click to add content" placeholder when no FAQs exist
        [Browsable(false)]
        public override bool IsEmpty =>
            this.Faqs == null || this.Faqs.Count == 0;

        protected override Vue3WidgetModel GetModel()
        {
            var faqs = this.Faqs ?? new List<FaqItem>();

            // Build plain HTML for search indexer
            var indexHtml = new StringBuilder();
            if (!string.IsNullOrEmpty(this.Heading))
                indexHtml.AppendFormat("<h2>{0}</h2>", this.Heading);
            foreach (var faq in faqs)
            {
                indexHtml.AppendFormat("<h3>{0}</h3>", faq.Question);
                indexHtml.Append(faq.Answer);
            }

            return new Vue3WidgetModel
            {
                ConfigJson = ServiceStack.Text.JsonSerializer.SerializeToString(new
                {
                    heading = this.Heading,
                    description = this.Description,
                    faqs = faqs.Select(f => new
                    {
                        question = f.Question,
                        answer = f.Answer
                    }).ToArray()
                }),
                IndexContent = indexHtml.ToString()
            };
        }

        #region Properties

        [Browsable(false)]
        public override string TemplateName => "Faq.Default";

        [Category("Content")]
        [DisplayName("Heading")]
        public string Heading { get; set; }

        [Category("Content")]
        [DisplayName("Description")]
        [DataType(customDataType: KnownFieldTypes.TextArea)]
        public string Description { get; set; }

        [Category("FAQs")]
        [DisplayName("FAQ Items")]
        [TableView(Reorderable = true, ColumnCount = 1)]
        [PropertyPersistence(PersistAsJson = true)]
        public IList<FaqItem> Faqs { get; set; } = new List<FaqItem>();

        #endregion
    }
}
