#pragma warning disable MCPEXP005 // MCP Skills is experimental in the C# SDK

using SitefinityCommunity.Mcp.Skills;

namespace SitefinityCommunity.Mcp.Tests.Unit;

/// <summary>
/// The skills the server serves over MCP are the repo's skills/ folder, embedded at build time. These
/// tests fail the build when a skill would not load (bad frontmatter, a stray file) or when a retired
/// skill leaks back in.
/// </summary>
[Trait("Category", "Unit")]
public sealed class EmbeddedSkillsTests
{
    private static readonly string SkillsDir = FindSkillsDir();

    [Fact]
    public void Every_Live_Skill_Folder_Is_Embedded_And_Loads()
    {
        var packages = EmbeddedSkills.LoadPackages();
        var names = packages.Select(p => p.Skill.ProtocolSkill!.Name).ToList();

        var expected = Directory.GetDirectories(SkillsDir)
            .Select(Path.GetFileName)
            .Where(n => n != "sitefinity-page-controls-map")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected, names);
    }

    [Fact]
    public void Retired_Skills_Are_Not_Served()
    {
        var names = EmbeddedSkills.LoadPackages().Select(p => p.Skill.ProtocolSkill!.Name);

        Assert.DoesNotContain("sitefinity-page-controls-map", names);
    }

    [Fact]
    public void Skills_Use_The_Standard_Uri_And_Carry_A_Verifiable_Manifest()
    {
        var page = EmbeddedSkills.LoadPackages().Single(p => p.Skill.ProtocolSkill!.Name == "sitefinity-page-inspector");
        var skill = page.Skill.ProtocolSkill!;

        Assert.Equal("skill://sitefinity-page-inspector/SKILL.md", skill.Uri);
        Assert.False(skill.Resources.IsDynamic);

        var entry = Assert.Single(skill.Resources.Entries!);
        Assert.StartsWith("sha256:", entry.Digest);
        Assert.True(entry.Size > 0);
    }

    [Fact]
    public void Reference_Files_Travel_With_Their_Skill()
    {
        var vue = EmbeddedSkills.LoadPackages().Single(p => p.Skill.ProtocolSkill!.Name == "sitefinity-vue3-vite8-guide");
        var uris = vue.Skill.ProtocolSkill!.Resources.Entries!.Select(e => e.Uri).ToList();

        var onDisk = Directory.GetFiles(Path.Combine(SkillsDir, "sitefinity-vue3-vite8-guide"), "*", SearchOption.AllDirectories).Length;

        Assert.Equal(onDisk, uris.Count);
        Assert.Contains("skill://sitefinity-vue3-vite8-guide/reference/vite.config.ts", uris);
    }

    private static string FindSkillsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "skills")))
        {
            dir = dir.Parent;
        }

        return dir is null
            ? throw new DirectoryNotFoundException("Could not find the repo's skills folder above the test output.")
            : Path.Combine(dir.FullName, "skills");
    }
}
