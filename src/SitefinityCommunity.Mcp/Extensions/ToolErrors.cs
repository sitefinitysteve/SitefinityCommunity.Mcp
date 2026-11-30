namespace SitefinityCommunity.Mcp.Extensions;

/// <summary>
/// Exceptions a tool must let escape instead of wrapping. The tool-call filter in <c>Program.cs</c>
/// handles them centrally: a <see cref="SitefinityBootstrappingException"/> also drops the stale
/// "key is valid" cache entry so the next call waits for Sitefinity, and a
/// <see cref="SitefinityCapabilityDisabledException"/> carries the admin-path message. A tool's own
/// <c>catch (Exception)</c> would otherwise swallow both and the filter would never see them.
/// </summary>
public static class ToolErrors
{
    /// <summary>Use as <c>catch (Exception ex) when (!ToolErrors.IsHandledByFilter(ex))</c>.</summary>
    public static bool IsHandledByFilter(Exception ex)
    {
        return ex is SitefinityBootstrappingException or SitefinityCapabilityDisabledException;
    }
}
