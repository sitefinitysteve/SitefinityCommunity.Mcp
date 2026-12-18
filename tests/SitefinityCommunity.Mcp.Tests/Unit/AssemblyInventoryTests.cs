using SitefinityCommunity.Mcp.SitefinityPlugin;

namespace SitefinityCommunity.Mcp.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class AssemblyInventoryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    public void Dispose() => this._root.Delete(true);

    [Fact]
    public void ComparesManifestAcrossPagesAndFiltersBothLists()
    {
        var bin = this._root.CreateSubdirectory("bin");
        var assembly = typeof(AssemblyInventoryTests).Assembly;
        var name = assembly.GetName();
        File.Copy(assembly.Location, Path.Combine(bin.FullName, name.Name + ".dll"));
        File.WriteAllText(Path.Combine(bin.FullName, "A.dll"), "invalid");
        File.WriteAllText(Path.Combine(this._root.FullName, "Web.config"), $"""
            <configuration>
              <runtime>
                <assemblyBinding xmlns="urn:schemas-microsoft-com:asm.v1">
                  <dependentAssembly>
                    <assemblyIdentity name="{name.Name}" culture="neutral" />
                    <bindingRedirect oldVersion="0.0.0.0-1.0.0.0" newVersion="{name.Version}" />
                    <bindingRedirect oldVersion="2.0.0.0" newVersion="99.0.0.0" />
                  </dependentAssembly>
                  <dependentAssembly>
                    <assemblyIdentity name="ZZMissing" />
                    <codeBase href="file:///private" />
                  </dependentAssembly>
                </assemblyBinding>
              </runtime>
            </configuration>
            """);

        var page = McpAssemblyReader.Read(this._root.FullName, "", 0, 1);
        Assert.Empty(page.Warnings);
        Assert.Equal(2, page.TotalDlls);
        Assert.Equal(3, page.TotalBindings);
        Assert.Equal(1, page.NextSkip);
        Assert.Equal("NativeOrInvalid", Assert.Single(page.Dlls).Status);
        Assert.Equal("Match", Assert.Single(page.Bindings).BinStatus);

        var filtered = McpAssemblyReader.Read(this._root.FullName, name.Name!.ToUpperInvariant() + ".DLL", 0, 50);
        Assert.Equal(name.Version!.ToString(), Assert.Single(filtered.Dlls).AssemblyVersion);
        Assert.Equal("VersionMismatch", filtered.Bindings.Last().BinStatus);
        Assert.Equal(2, filtered.TotalBindings);
        Assert.Null(filtered.NextSkip);

        var missing = McpAssemblyReader.Read(this._root.FullName, "missing", 0, 50);
        Assert.Empty(missing.Dlls);
        Assert.Equal("NotInBin", Assert.Single(missing.Bindings).BinStatus);
    }

    [Fact]
    public void ReportsUnavailableBinAndRejectsDtdWithoutReturningConfig()
    {
        File.WriteAllText(Path.Combine(this._root.FullName, "Web.config"),
            "<!DOCTYPE configuration [<!ENTITY value 'private'>]><configuration/>");
        var result = McpAssemblyReader.Read(this._root.FullName, "", 0, 50);
        Assert.Equal(2, result.Warnings.Count);
        Assert.DoesNotContain("private", string.Join(" ", result.Warnings));
    }
}
