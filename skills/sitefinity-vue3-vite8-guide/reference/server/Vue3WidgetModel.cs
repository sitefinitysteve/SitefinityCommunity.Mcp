namespace YourApp.Controls.Mvc.Models.Vue3
{
    public class Vue3WidgetModel
    {
        /// <summary>
        /// JSON-serialized widget configuration. Rendered into a data island
        /// in the .cshtml view for Vue to parse client-side.
        /// </summary>
        public string ConfigJson { get; set; }

        /// <summary>
        /// Plain HTML for Sitefinity's Lucene search indexer.
        /// Rendered server-side only when Util.IsIndexingMode is true.
        /// </summary>
        public string IndexContent { get; set; }
    }
}
