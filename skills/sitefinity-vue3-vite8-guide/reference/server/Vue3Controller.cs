using System.ComponentModel;
using System.Web.Mvc;
using YourApp.Controls.Code;
using YourApp.Controls.Mvc.Models.Vue3;
using Telerik.Sitefinity.Web.UI;

namespace YourApp.Controls.Mvc.Controllers
{
    /// <summary>
    /// Base controller for all Vue 3 widgets that use the data-island pattern.
    ///
    /// During normal rendering: returns the Razor view with ConfigJson.
    /// During Sitefinity's Lucene index crawl: returns IndexContent as plain HTML
    /// so the search indexer can find content without executing JavaScript.
    ///
    /// Implements ICustomWidgetVisualization so Sitefinity shows a
    /// "Click to add content" placeholder when the widget has no content.
    /// </summary>
    public abstract class Vue3Controller : Controller, ICustomWidgetVisualization
    {
        public virtual ActionResult Index()
        {
            var model = this.GetModel();

            if (Util.IsIndexingMode)
                return Content(model.IndexContent ?? string.Empty);

            return View(this.TemplateName, model);
        }

        protected override void HandleUnknownAction(string actionName)
        {
            var model = this.GetModel();

            if (Util.IsIndexingMode)
            {
                Content(model.IndexContent ?? string.Empty)
                    .ExecuteResult(this.ControllerContext);
                return;
            }

            View(this.TemplateName, model).ExecuteResult(this.ControllerContext);
        }

        /// <summary>Build the view model. Each widget controller implements this.</summary>
        protected abstract Vue3WidgetModel GetModel();

        [Browsable(false)]
        public abstract string TemplateName { get; }

        /// <summary>
        /// When true, Sitefinity shows EmptyLinkText in design mode instead of
        /// rendering the widget. Override in list-based controllers.
        /// </summary>
        [Browsable(false)]
        public virtual bool IsEmpty => false;

        [Browsable(false)]
        public virtual string EmptyLinkText => "Click to add content";
    }
}
