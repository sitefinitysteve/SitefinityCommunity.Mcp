using System.Reflection;
using SitefinityCommunity.Mcp.Resources;

namespace SitefinityCommunity.Mcp.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class SitefinityDocsResourcesTests
{
    [Fact]
    public void EmbeddedResource_Exists()
    {
        using var stream = SitefinityCommunity.Mcp.Skills.EmbeddedSkills.OpenFile(SitefinityDocsResources.SkillFile);

        Assert.NotNull(stream);
        Assert.True(stream.Length > 0);
    }

    [Fact]
    public void GetWidgetDesignerAttributes_ReturnsMarkdownContent()
    {
        var result = SitefinityDocsResources.GetWidgetDesignerAttributes();

        Assert.NotNull(result);
        Assert.NotEmpty(result);
        Assert.StartsWith("# Sitefinity Widget Designer Attributes Reference", result);
    }

    [Fact]
    public void GetWidgetDesignerAttributes_ContainsExpectedSections()
    {
        var result = SitefinityDocsResources.GetWidgetDesignerAttributes();

        Assert.Contains("## Field Types", result);
        Assert.Contains("## Display Attributes", result);
        Assert.Contains("## Validation Attributes", result);
        Assert.Contains("## Conditional Visibility", result);
        Assert.Contains("## Content Selectors", result);
        Assert.Contains("## KnownFieldTypes Reference", result);
        Assert.Contains("## Links (LinkModel)", result);
    }

    [Fact]
    public void GetWidgetDesignerAttributes_Serves_The_Skill_Without_Its_Frontmatter()
    {
        var result = SitefinityDocsResources.GetWidgetDesignerAttributes();

        Assert.DoesNotContain("name: sitefinity-designer-attributes", result);
        Assert.False(result.StartsWith("---", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("---\nname: x\ndescription: y\n---\n\n# Title\nbody", "# Title\nbody")]
    [InlineData("# No frontmatter\nbody", "# No frontmatter\nbody")]
    [InlineData("---\nunterminated", "---\nunterminated")]
    public void StripFrontmatter_Removes_Only_A_Leading_Yaml_Block(string input, string expected)
    {
        Assert.Equal(expected, SitefinityDocsResources.StripFrontmatter(input));
    }

    [Fact]
    public void GetWidgetDesignerAttributes_ReturnsSameInstanceOnMultipleCalls()
    {
        var result1 = SitefinityDocsResources.GetWidgetDesignerAttributes();
        var result2 = SitefinityDocsResources.GetWidgetDesignerAttributes();

        Assert.Same(result1, result2);
    }

    [Fact]
    public void ResourceClass_HasMcpServerResourceTypeAttribute()
    {
        var attr = typeof(SitefinityDocsResources)
            .GetCustomAttribute(typeof(ModelContextProtocol.Server.McpServerResourceTypeAttribute));

        Assert.NotNull(attr);
    }

    [Fact]
    public void GetWidgetDesignerAttributes_HasMcpServerResourceAttribute()
    {
        var method = typeof(SitefinityDocsResources)
            .GetMethod(nameof(SitefinityDocsResources.GetWidgetDesignerAttributes));

        Assert.NotNull(method);

        var attr = method.GetCustomAttribute(typeof(ModelContextProtocol.Server.McpServerResourceAttribute));
        Assert.NotNull(attr);
    }
}
