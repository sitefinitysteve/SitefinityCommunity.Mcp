// ============================================================================
// SitefinityCommunity.Mcp - Sitefinity Plugin
// Drop this file into your Sitefinity web app project.
// Registered automatically via McpInit.Register();
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using ServiceStack;
using Telerik.Sitefinity.Data;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    /// <summary>
    /// Identity of this plugin build, reported by <c>GET /mcp/ping</c> so the MCP server can tell the
    /// operator when the copy of the plugin installed in the Sitefinity project has fallen behind.
    /// <para>
    /// <b>Bump <c>Version</c> on every release.</b> It is one of FOUR places the version lives, and
    /// they must agree: this constant, <c>src/SitefinityCommunity.Mcp/SitefinityCommunity.Mcp.csproj</c>
    /// (<c>Version</c>), <c>npm/package.json</c> (<c>version</c>), and the new section in
    /// <c>CHANGELOG.md</c>. A stale constant makes a current plugin look out of date.
    /// </para>
    /// </summary>
    public static class McpPluginInfo
    {
        /// <summary>Semantic version of this plugin source drop.</summary>
        public const string Version = "3.12.0";
    }

    /// <summary>
    /// ServiceStack plugin that registers all MCP REST endpoints.
    /// Endpoints are available at /RestApi/mcp/*
    /// </summary>
    public class McpServicePlugin : IPlugin
    {
        public void Register(IAppHost appHost)
        {
            appHost.RegisterService(typeof(McpLogService));
            appHost.RegisterService(typeof(McpMetadataService));
            appHost.RegisterService(typeof(McpContentService));
            appHost.RegisterService(typeof(McpFormsService));
            appHost.RegisterService(typeof(McpConfigService));
            appHost.RegisterService(typeof(McpSettingsSearchService));
            appHost.RegisterService(typeof(McpWhereUsedService));
            appHost.RegisterService(typeof(McpPermissionsService));
            appHost.RegisterService(typeof(McpSystemLogService));
            appHost.RegisterService(typeof(McpTasksService));
            appHost.RegisterService(typeof(McpAssembliesService));
            appHost.RegisterService(typeof(McpMaintenanceService));
        }
    }

    /// <summary>
    /// Request-lifetime elevation for the Sitefinity managers an MCP handler reads through. An MCP
    /// request carries no Sitefinity identity, so an un-elevated provider can legitimately return
    /// nothing at all.
    /// <para>
    /// Wraps Sitefinity's own <c>ElevatedModeRegion</c>, which records each provider's previous
    /// <c>SuppressSecurityChecks</c> value and restores it on dispose. Regions are disposed in reverse
    /// order, so elevating the same cached manager twice still unwinds to its original state. Never set
    /// <c>SuppressSecurityChecks</c> by hand: <c>GetManager()</c> returns a manager cached for the
    /// request, so a flag left on leaks into every later read that shares it, and a hand-written
    /// <c>finally { ... = false; }</c> switches it off underneath an outer caller that still needs it.
    /// </para>
    /// <para>
    /// The scope is owned by the HANDLER, not by a resolver helper: a page node or content item is
    /// lazily loaded after the helper returns it, so elevation has to outlive the lookup.
    /// </para>
    /// </summary>
    public sealed class McpElevationScope : IDisposable
    {
        private readonly List<Action> restores = new List<Action>();

        /// <summary>
        /// Elevates one manager for the rest of this scope. Best-effort: a manager that cannot be
        /// elevated is left as-is and the read is attempted anyway, as before.
        /// </summary>
        /// <param name="manager">A Sitefinity manager (anything deriving from <c>ManagerBase</c>).</param>
        public void Elevate(object manager)
        {
            if (manager == null)
            {
                return;
            }

            try
            {
                var typed = manager as IManager;

                if (typed != null)
                {
                    if (typed.Provider == null)
                    {
                        return;
                    }

                    var region = new ElevatedModeRegion(typed);
                    this.restores.Add(region.Dispose);
                    return;
                }

                // Not an IManager on this Sitefinity version: fall back to the provider property by
                // reflection, still capturing and restoring the previous value.
                var providerProp = manager.GetType().GetProperty("Provider", BindingFlags.Public | BindingFlags.Instance);
                var provider = providerProp == null ? null : providerProp.GetValue(manager, null);
                var suppress = provider == null
                    ? null
                    : provider.GetType().GetProperty("SuppressSecurityChecks", BindingFlags.Public | BindingFlags.Instance);

                if (suppress == null || !suppress.CanWrite || !suppress.CanRead)
                {
                    return;
                }

                var previous = suppress.GetValue(provider, null);
                suppress.SetValue(provider, true, null);
                this.restores.Add(() => suppress.SetValue(provider, previous, null));
            }
            catch (Exception)
            {
                // Best-effort: the read is attempted either way.
            }
        }

        /// <summary>Restores every elevated provider, most recent first.</summary>
        public void Dispose()
        {
            for (var i = this.restores.Count - 1; i >= 0; i--)
            {
                try
                {
                    this.restores[i]();
                }
                catch (Exception)
                {
                    // Keep unwinding the rest.
                }
            }

            this.restores.Clear();
        }
    }
}
