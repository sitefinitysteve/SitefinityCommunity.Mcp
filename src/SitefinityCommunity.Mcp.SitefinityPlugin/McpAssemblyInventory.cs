using System.Collections.Generic;

#if NET
#nullable disable
namespace SitefinityCommunity.Mcp.Models
#else
namespace SitefinityCommunity.Mcp.SitefinityPlugin
#endif
{
    public class AssemblyInventory
    {
        public int TotalDlls { get; set; }
        public int TotalBindings { get; set; }
        public int? NextSkip { get; set; }
        public List<BinDll> Dlls { get; set; } = new List<BinDll>();
        public List<AssemblyBindingInfo> Bindings { get; set; } = new List<AssemblyBindingInfo>();
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public class BinDll
    {
        public string FileName { get; set; }
        public string FileVersion { get; set; }
        public string Name { get; set; }
        public string AssemblyVersion { get; set; }
        public string PublicKeyToken { get; set; }
        public string Culture { get; set; }
        public string Status { get; set; }
    }

    public class AssemblyBindingInfo
    {
        public string Name { get; set; }
        public string PublicKeyToken { get; set; }
        public string Culture { get; set; }
        public string AppliesTo { get; set; }
        public string OldVersion { get; set; }
        public string NewVersion { get; set; }
        public string BinStatus { get; set; }
    }
}
