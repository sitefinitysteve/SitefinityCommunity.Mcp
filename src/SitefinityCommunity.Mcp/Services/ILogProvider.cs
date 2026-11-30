using SitefinityCommunity.Mcp.Models;

namespace SitefinityCommunity.Mcp.Services;

/// <summary>
/// Abstract interface over local filesystem and remote HTTP log access.
/// </summary>
public interface ILogProvider
{
    Task<IReadOnlyList<LogFileInfo>> ListFilesAsync(CancellationToken ct = default);
    /// <summary>
    /// Reads the end of a log file, already secret-redacted. <paramref name="tailBytes"/> bounds how
    /// much is read (0 = the whole file).
    /// </summary>
    Task<string> ReadFileAsync(string fileName, int tailBytes = LogTail.DefaultTailBytes, CancellationToken ct = default);
    Task<IReadOnlyList<LogSearchResult>> SearchAsync(
        string pattern,
        int contextLines,
        bool caseSensitive,
        string? fileName = null,
        int maxMatches = 0,
        CancellationToken ct = default);
}
