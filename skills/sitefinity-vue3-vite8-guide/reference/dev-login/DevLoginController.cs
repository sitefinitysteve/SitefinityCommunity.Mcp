using System;
using System.Web;
using System.Web.Mvc;
using Telerik.Sitefinity.Data;
using Telerik.Sitefinity.Frontend.Mvc.Infrastructure.Controllers.Attributes;
using Telerik.Sitefinity.Mvc;
using Telerik.Sitefinity.Security;
using Telerik.Sitefinity.Security.Model;
using Telerik.Sitefinity.Services;
using Telerik.Sitefinity.Web.UI;
using YourApp.Controls.Code;

namespace YourApp.Controls.Mvc.Controllers.DevLogin
{
    /// <summary>
    /// Dev impersonation controller. Authenticates as a Sitefinity user
    /// by username and redirects to a target page.
    ///
    /// Setup: Create a Sitefinity page (e.g. at path /dev/login),
    ///        drop this widget on it, and publish.
    ///
    /// Usage: /dev/login?user=admin@example.com&amp;returnurl=/dashboard
    ///
    /// Only works when Util.IsDev is true. Returns a blank page otherwise.
    /// </summary>
    [EnhanceViewEnginesAttribute]
    [ControllerToolboxItem(
        Name = "DevLogin_MVC",
        Title = "Dev Login",
        SectionName = "Developer",
        CssClass = "sfLoginIcn sfMvcIcn"
    )]
    [IndexRenderMode(IndexRenderModes.NoOutput)]
    public class DevLoginController : Controller
    {
        public ActionResult Index(string user, string returnUrl)
        {
            // Do nothing in design mode or on non-dev environments
            if (SystemManager.IsDesignMode || !Util.IsDev)
                return View("Default");

            if (string.IsNullOrWhiteSpace(user))
                return Content("Missing ?user= parameter");

            // Impersonate the requested user via Sitefinity's security API
            UserManager userManager = UserManager.GetManager();
            using (new ElevatedModeRegion(userManager))
            {
                User sfUser = userManager.GetUser(user);
                if (sfUser == null)
                    return Content($"User '{user}' not found in Sitefinity");

                SecurityManager.AuthenticateUser(null, user, true, out sfUser);
            }

            // env=prod sets a server-side session variable that Vue3.cshtml reads
            // to serve the production build instead of the Vite dev server.
            // Without env=prod, the variable is cleared so HMR mode is restored.
            var env = Request.QueryString["env"];
            if ("prod".Equals(env, StringComparison.OrdinalIgnoreCase))
            {
                Session["vite_prod"] = "1";
            }
            else
            {
                Session.Remove("vite_prod");
            }

            return Redirect(string.IsNullOrEmpty(returnUrl) ? "/" : returnUrl);
        }
    }
}
