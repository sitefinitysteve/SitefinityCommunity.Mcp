using System.Text;

namespace SitefinityCommunity.Mcp.Services;

/// <summary>
/// Reads only the end of a log file. Production logs run to hundreds of megabytes and the read
/// tool only ever shows the newest entries, so loading the whole file is wasted memory and time.
/// </summary>
public static class LogTail
{
    /// <summary>
    /// How much of a file <c>sitefinity_read_log_file</c> reads. 4 MB holds thousands of
    /// Sitefinity entries, far more than the 50-entry maximum the tool returns.
    /// </summary>
    public const int DefaultTailBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Returns the last <paramref name="maxBytes"/> of the stream as text. When the read starts
    /// mid-file, the partial first line is dropped: a newline byte never occurs inside a UTF-8
    /// multi-byte sequence, so cutting there also never splits a character.
    /// </summary>
    public static async Task<string> ReadAsync(Stream stream, int maxBytes, CancellationToken ct = default)
    {
        if (maxBytes <= 0 || stream.Length <= maxBytes)
        {
            using var whole = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            return await whole.ReadToEndAsync(ct);
        }

        stream.Seek(-maxBytes, SeekOrigin.End);
        var buffer = new byte[maxBytes];
        var read = 0;

        while (read < maxBytes)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, maxBytes - read), ct);

            if (n == 0)
            {
                break;
            }

            read += n;
        }

        var start = Array.IndexOf(buffer, (byte)'\n', 0, read);
        start = start < 0 ? 0 : start + 1;
        return Encoding.UTF8.GetString(buffer, start, read - start);
    }
}
