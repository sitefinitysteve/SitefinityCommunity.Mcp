using ServiceStack;
using System.Web;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    [McpApiKey]
    public class McpAssembliesService : Service
    {
        public AssemblyInventory Get(ListAssemblies request)
        {
            McpCapabilities.EnsureEnabled(McpCapabilities.Assemblies);
            return McpAssemblyReader.Read(HttpRuntime.AppDomainAppPath, request.Name, request.Skip, request.Take);
        }
    }
}
