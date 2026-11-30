// The MCP Skills extension is experimental in the C# SDK (2.4.0). Contain the opt-in here so the
// rest of the server never touches the evaluation-only API.
#pragma warning disable MCPEXP005

using System.Reflection;
using System.Text;
using ModelContextProtocol.Extensions.Skills;

namespace SitefinityCommunity.Mcp.Skills;

/// <summary>
/// Builds MCP skill packages (SEP-2640) from the repo's <c>skills/</c> folder, which the csproj embeds
/// into this assembly under the logical name <c>SkillSource/{skill}/{path}</c>. Embedding keeps the
/// skills welded to the server version, exactly like the plugin sources: updating the server updates
/// the skills, and a retired skill (excluded in the csproj) simply stops being listed.
/// </summary>
public static class EmbeddedSkills
{
    /// <summary>Logical-name prefix of every embedded skill file.</summary>
    public const string ResourcePrefix = "SkillSource/";

    /// <summary>
    /// One package per embedded skill folder, in name order. Each skill's URI is the SDK default,
    /// <c>skill://{frontmatter name}/SKILL.md</c>. Throws when a skill is malformed, so a broken
    /// skill fails at build/test time (EmbeddedSkillsTests) rather than silently disappearing.
    /// </summary>
    public static IReadOnlyList<McpServerSkillPackage> LoadPackages()
    {
        return ReadFiles()
            .Select(skill => McpServerSkillPackage.Create(skill.Value))
            .ToList();
    }

    /// <summary>
    /// Opens one embedded skill file by its '/'-separated path (for example
    /// <c>sitefinity-designer-attributes/SKILL.md</c>), or returns null. The embedded name carries the
    /// build OS's separator after the skill folder, so the match normalizes it.
    /// </summary>
    public static Stream? OpenFile(string skillRelativePath)
    {
        var assembly = typeof(EmbeddedSkills).Assembly;
        var wanted = ResourcePrefix + skillRelativePath;

        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => string.Equals(n.Replace('\\', '/'), wanted, StringComparison.Ordinal));

        return name is null ? null : assembly.GetManifestResourceStream(name);
    }

    /// <summary>The embedded files grouped by skill folder name.</summary>
    internal static SortedDictionary<string, List<McpServerSkillFile>> ReadFiles()
    {
        var assembly = typeof(EmbeddedSkills).Assembly;
        var skills = new SortedDictionary<string, List<McpServerSkillFile>>(StringComparer.Ordinal);

        foreach (var resourceName in assembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            // %(RecursiveDir) carries the build OS's separator; skill paths always use '/'.
            var relative = resourceName[ResourcePrefix.Length..].Replace('\\', '/');
            var slash = relative.IndexOf('/');

            if (slash <= 0 || slash == relative.Length - 1)
            {
                continue;
            }

            var skillName = relative[..slash];
            var path = relative[(slash + 1)..];

            if (!skills.TryGetValue(skillName, out var files))
            {
                files = new List<McpServerSkillFile>();
                skills[skillName] = files;
            }

            files.Add(McpServerSkillFile.FromText(path, ReadText(assembly, resourceName)));
        }

        return skills;
    }

    private static string ReadText(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded skill file '{resourceName}' not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}

/// <summary>Registration helper so <c>Program.cs</c> stays free of experimental API calls.</summary>
public static class EmbeddedSkillsBuilderExtensions
{
    /// <summary>
    /// Registers every embedded skill when <paramref name="enabled"/> is true; otherwise leaves the
    /// server exactly as it was (no extension capability, no extra resources).
    /// </summary>
    public static Microsoft.Extensions.DependencyInjection.IMcpServerBuilder WithEmbeddedSkills(
        this Microsoft.Extensions.DependencyInjection.IMcpServerBuilder builder, bool enabled)
    {
        return enabled ? builder.WithSkillPackages(EmbeddedSkills.LoadPackages()) : builder;
    }
}
