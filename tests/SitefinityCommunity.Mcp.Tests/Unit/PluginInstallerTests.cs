using SitefinityCommunity.Mcp.Cli;

namespace SitefinityCommunity.Mcp.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class PluginInstallerTests : IDisposable
{
    private const string ClassicProject = """
        <?xml version="1.0" encoding="utf-8"?>
        <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <ItemGroup>
            <Compile Include="Global.asax.cs" />
          </ItemGroup>
          <ItemGroup>
            <Compile Include="Code\Mcp\SitefinityCommunity\McpInit.cs" />
            <Compile Include="Code\Mcp\SitefinityCommunity\McpOldFile.cs" />
          </ItemGroup>
          <ItemGroup>
            <Content Include="web.config" />
          </ItemGroup>
        </Project>
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sf-mcp-installer-" + Guid.NewGuid().ToString("N"));

    public PluginInstallerTests()
    {
        Directory.CreateDirectory(this._dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(this._dir, recursive: true);
        }
        catch (IOException)
        {
            // best effort
        }
    }

    [Fact]
    public void Removes_Plugin_Files_The_Current_Version_No_Longer_Ships()
    {
        File.WriteAllText(Path.Combine(this._dir, "McpInit.cs"), "// current");
        File.WriteAllText(Path.Combine(this._dir, "McpOldFile.cs"), "// removed upstream");
        File.WriteAllText(Path.Combine(this._dir, "README.md"), "not a source file");

        var removed = PluginInstaller.RemoveStaleSources(this._dir, ["McpInit.cs"]);

        Assert.Equal(["McpOldFile.cs"], removed);
        Assert.True(File.Exists(Path.Combine(this._dir, "McpInit.cs")));
        Assert.True(File.Exists(Path.Combine(this._dir, "README.md")));
    }

    [Fact]
    public void Project_Update_Replaces_Stale_Entries_And_Is_Idempotent()
    {
        var csproj = Path.Combine(this._dir, "Site.csproj");
        File.WriteAllText(csproj, ClassicProject);
        string[] files = ["McpInit.cs", "McpLogService.cs"];

        var pruned = PluginInstaller.UpdateProjectXml(csproj, files);
        var afterFirst = File.ReadAllText(csproj);
        PluginInstaller.UpdateProjectXml(csproj, files);
        var afterSecond = File.ReadAllText(csproj);

        Assert.Equal(2, pruned);
        Assert.Equal(afterFirst, afterSecond);
        Assert.DoesNotContain("McpOldFile.cs", afterFirst);
        Assert.Contains(@"Code\Mcp\SitefinityCommunity\McpLogService.cs", afterFirst);
        Assert.DoesNotContain("<ItemGroup>\n  </ItemGroup>", afterFirst.Replace("\r\n", "\n"));
        Assert.DoesNotContain("<ItemGroup />", afterFirst);
        Assert.Equal(3, CountOccurrences(afterFirst, "<ItemGroup>"));
        Assert.Contains("Global.asax.cs", afterFirst);
    }

    [Fact]
    public void Sdk_Style_Project_Is_Left_Alone()
    {
        var csproj = Path.Combine(this._dir, "Sdk.csproj");
        const string sdk = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup /></Project>""";
        File.WriteAllText(csproj, sdk);

        Assert.Null(PluginInstaller.UpdateProjectXml(csproj, ["McpInit.cs"]));
        Assert.Equal(sdk, File.ReadAllText(csproj));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
