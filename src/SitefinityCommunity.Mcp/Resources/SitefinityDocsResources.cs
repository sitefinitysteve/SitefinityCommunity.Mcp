using System.ComponentModel;
using ModelContextProtocol.Server;
using SitefinityCommunity.Mcp.Skills;

namespace SitefinityCommunity.Mcp.Resources;

/// <summary>
/// MCP resources that expose static Sitefinity reference documentation embedded in the assembly.
/// Currently provides the widget designer attributes reference, which Claude Code reads when
/// building or modifying widget property editors.
/// </summary>
[McpServerResourceType]
public sealed class SitefinityDocsResources
{
    // Lazy-load + cache the embedded markdown so subsequent reads skip the stream/reader overhead.
    // The resource is skills/sitefinity-designer-attributes/SKILL.md itself (one copy, no drift), taken
    // from the same embed that serves the skills over MCP (see Skills/EmbeddedSkills.cs).
    internal const string SkillFile = "sitefinity-designer-attributes/SKILL.md";

    private static readonly Lazy<string> WidgetDesignerAttributesContent = new(() =>
    {
        using var stream = EmbeddedSkills.OpenFile(SkillFile)
            ?? throw new InvalidOperationException("Embedded resource 'skills/sitefinity-designer-attributes/SKILL.md' not found.");
        using var reader = new StreamReader(stream);
        return StripFrontmatter(reader.ReadToEnd());
    });

    /// <summary>
    /// Removes a leading YAML frontmatter block (<c>---</c> … <c>---</c>) so a SKILL.md reads as plain
    /// reference markdown. Text without frontmatter is returned unchanged.
    /// </summary>
    internal static string StripFrontmatter(string markdown)
    {
        var text = markdown.Replace("\r\n", "\n");

        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return markdown;
        }

        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);

        return end < 0 ? markdown : text[(end + 5)..].TrimStart('\n');
    }

    [McpServerResource(
        Name = "sitefinity_widget_designer_attributes",
        Title = "Sitefinity Widget Designer Attributes Reference",
        MimeType = "text/markdown")]
    [Description(
        "Complete reference for all Sitefinity widget designer attributes — field types, display attributes, " +
        "validation, sections, conditional visibility, content selectors, color palettes, complex objects, " +
        "TableView, choice fields, LinkModel, media items, KnownFieldTypes, and PropertyCategory. " +
        "Read this resource before building or modifying Sitefinity widget property editors.")]
    public static string GetWidgetDesignerAttributes() => WidgetDesignerAttributesContent.Value;
}
