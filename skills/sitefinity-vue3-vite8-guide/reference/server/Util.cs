using System;
using System.IO;
using System.Security.Cryptography;
using System.Web;
using System.Web.Hosting;
using Telerik.Sitefinity.Services;

namespace YourApp.Controls.Code
{
    public static class Util
    {
        /// <summary>
        /// True when running on the dev/staging environment.
        /// Used to gate the CI login controller and Vite dev server.
        /// Adjust the hostname check to match your dev domain.
        /// </summary>
        public static bool IsDev
        {
            get
            {
                var context = SystemManager.CurrentHttpContext;
                if (context != null)
                    return context.Request.Url.Host.Contains("dev.yourapp.com");
                return false;
            }
        }

        /// <summary>
        /// True when Sitefinity's Lucene search indexer is rendering the page.
        /// The indexer sets "IsInIndexMode" in Page.Items before rendering.
        /// </summary>
        public static bool IsIndexingMode
        {
            get
            {
                var page = SystemManager.CurrentHttpContext?.CurrentHandler
                    as System.Web.UI.Page;
                return page?.Items["IsInIndexMode"] != null;
            }
        }

        /// <summary>
        /// Generates an 8-character content hash for cache busting.
        /// Returns a fallback version string if the file doesn't exist.
        ///
        /// For production, consider caching the result keyed by
        /// (virtualPath + lastWriteTimeUtc) so you're not re-hashing
        /// on every request. HttpRuntime.Cache or a ConcurrentDictionary
        /// both work well here.
        /// </summary>
        public static string FileHash(string virtualPath)
        {
            try
            {
                var physicalPath = HostingEnvironment.MapPath("~" + virtualPath);
                if (physicalPath == null || !File.Exists(physicalPath))
                    return "1";

                using (var md5 = MD5.Create())
                using (var stream = File.OpenRead(physicalPath))
                {
                    var hash = md5.ComputeHash(stream);
                    return BitConverter.ToString(hash)
                        .Replace("-", "").Substring(0, 8).ToLower();
                }
            }
            catch
            {
                return "1";
            }
        }
    }
}
