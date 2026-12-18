#if NET
#nullable disable
using SitefinityCommunity.Mcp.Models;
#endif
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    internal static class McpAssemblyReader
    {
        private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

        internal static AssemblyInventory Read(string root, string name, int skip, int take)
        {
            var result = new AssemblyInventory();
            var filter = (name ?? "").Trim();

            if (filter.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                filter = filter.Substring(0, filter.Length - 4);
            }

            skip = Math.Max(0, skip);
            take = take <= 0 ? 50 : Math.Min(take, 100);
            var files = new List<BinDll>();
            bool available = false;

            try
            {
                foreach (var path in Directory.GetFiles(Path.Combine(root, "bin")))
                {
                    if (Names.Equals(Path.GetExtension(path), ".dll"))
                    {
                        files.Add(Inspect(path));
                    }
                }

                available = true;
            }
            catch (Exception ex)
            {
                result.Warnings.Add("Cannot inventory bin (" + ex.GetType().Name + "). DLL presence is unknown.");
            }

            var matches = files.Where(f => Contains(f.FileName, filter) || Contains(f.Name, filter))
                .OrderBy(f => f.FileName, Names).ToList();
            result.TotalDlls = matches.Count;
            result.Dlls = matches.Skip(skip).Take(take).ToList();

            try
            {
                var bindings = ReadBindings(Path.Combine(root, "Web.config"), result.Warnings)
                    .Where(b => Contains(b.Name, filter)).OrderBy(b => b.Name, Names).ToList();
                result.TotalBindings = bindings.Count;
                result.Bindings = bindings.Skip(skip).Take(take).ToList();

                foreach (var binding in result.Bindings)
                {
                    binding.BinStatus = available ? Compare(binding, files) : "Unknown";
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add("Cannot read Web.config bindings (" + ex.GetType().Name + ").");
            }

            if (Math.Max(result.TotalDlls, result.TotalBindings) - skip > take)
            {
                result.NextSkip = skip + take;
            }

            return result;
        }

        private static bool Contains(string value, string filter)
        {
            return value != null && value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static BinDll Inspect(string path)
        {
            var row = new BinDll { FileName = Path.GetFileName(path) };

            try
            {
                // Read the manifest without loading code into the site's application domain.
                var identity = AssemblyName.GetAssemblyName(path);
                row.Name = identity.Name;
                row.AssemblyVersion = identity.Version.ToString();
                row.Culture = string.IsNullOrEmpty(identity.CultureName) ? "neutral" : identity.CultureName;
                var token = identity.GetPublicKeyToken();
                row.PublicKeyToken = token == null || token.Length == 0 ? "null" :
                    BitConverter.ToString(token).Replace("-", "").ToLowerInvariant();
                row.Status = "Managed";
            }
            catch (BadImageFormatException)
            {
                row.Status = "NativeOrInvalid";
            }
            catch (Exception)
            {
                row.Status = "Unreadable";
            }

            try
            {
                row.FileVersion = McpSecretRedactor.Redact(FileVersionInfo.GetVersionInfo(path).FileVersion);
            }
            catch (Exception)
            {
                // The Windows version resource is optional and independent of the manifest.
            }

            return row;
        }

        private static IEnumerable<AssemblyBindingInfo> ReadBindings(string path, List<string> warnings)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            XDocument document;

            using (var reader = XmlReader.Create(path, settings))
            {
                document = XDocument.Load(reader);
            }

            var runtime = document.Root.Element("runtime");

            if (runtime == null)
            {
                yield break;
            }

            if (runtime.Attribute("configSource") != null || runtime.Attribute("configProtectionProvider") != null)
            {
                warnings.Add("External or encrypted runtime configuration is not inspected.");
                yield break;
            }

            foreach (var group in runtime.Elements().Where(e => e.Name.LocalName == "assemblyBinding"))
            {
                var ns = group.Name.Namespace;

                if (ns.NamespaceName != "urn:schemas-microsoft-com:asm.v1")
                {
                    warnings.Add("Unexpected assemblyBinding namespace. The CLR may ignore these entries.");
                }

                foreach (var item in group.Elements(ns + "dependentAssembly"))
                {
                    var id = item.Element(ns + "assemblyIdentity");

                    if (string.IsNullOrWhiteSpace((string)id?.Attribute("name")))
                    {
                        warnings.Add("Skipped dependentAssembly without an identity name.");
                        continue;
                    }

                    foreach (var redirect in item.Elements(ns + "bindingRedirect").DefaultIfEmpty())
                    {
                        yield return new AssemblyBindingInfo
                        {
                            Name = AttributeValue(id, "name"),
                            Culture = AttributeValue(id, "culture"),
                            PublicKeyToken = AttributeValue(id, "publicKeyToken"),
                            AppliesTo = AttributeValue(group, "appliesTo"),
                            OldVersion = AttributeValue(redirect, "oldVersion"),
                            NewVersion = AttributeValue(redirect, "newVersion")
                        };
                    }
                }
            }
        }

        private static string AttributeValue(XElement element, string name)
        {
            var value = (string)element?.Attribute(name);
            return value == null ? null : McpSecretRedactor.Redact(value.Trim());
        }

        private static string Compare(AssemblyBindingInfo binding, List<BinDll> files)
        {
            var named = files.Where(f => f.Status == "Managed" && Names.Equals(f.Name, binding.Name)).ToList();

            if (named.Count == 0)
            {
                var dll = files.FirstOrDefault(f => Names.Equals(f.FileName, binding.Name + ".dll"));

                if (dll == null)
                {
                    return "NotInBin";
                }

                return dll.Status == "Managed" ? "IdentityMismatch" : "Unknown";
            }

            var identities = named.Where(f =>
                (binding.PublicKeyToken == null || Names.Equals(f.PublicKeyToken, binding.PublicKeyToken)) &&
                (binding.Culture == null || Names.Equals(f.Culture, binding.Culture))).ToList();

            if (identities.Count == 0)
            {
                return "IdentityMismatch";
            }

            if (binding.NewVersion == null)
            {
                return "Present";
            }

            return identities.Any(f => f.AssemblyVersion == binding.NewVersion) ? "Match" : "VersionMismatch";
        }
    }
}

