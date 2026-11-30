using System.Text;
using SitefinityCommunity.Mcp.Services;

namespace SitefinityCommunity.Mcp.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class LogReadingTests : IDisposable
{
    private const string Separator = "----------------------------------------";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sf-mcp-logtests-" + Guid.NewGuid().ToString("N"));

    public LogReadingTests()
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
    public async Task LogTail_Returns_Whole_Small_File()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("a\nb\nc\n"));

        var text = await LogTail.ReadAsync(stream, 1024);

        Assert.Equal("a\nb\nc\n", text);
    }

    [Fact]
    public async Task LogTail_Drops_The_Partial_First_Line_And_Keeps_Multibyte_Characters()
    {
        var content = new StringBuilder();

        for (var i = 0; i < 200; i++)
        {
            content.Append("line ").Append(i).Append(" café ✓\n");
        }

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content.ToString()));

        var text = await LogTail.ReadAsync(stream, 300);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.All(lines, l => Assert.Matches(@"^line \d+ café ✓$", l));
        Assert.EndsWith("line 199 café ✓", lines[^1]);
        Assert.True(Encoding.UTF8.GetByteCount(text) <= 300);
    }

    [Fact]
    public void Parser_Treats_A_Separatorless_File_As_One_Entry_Per_Line()
    {
        var audit = "2026-11-30T10:00:00Z | ip=10.0.0.1 | xff=- | GET /RestApi/mcp/ping | - | auth=valid\n" +
                    "2026-11-30T10:00:05Z | ip=10.0.0.2 | xff=- | GET /RestApi/mcp/logs | - | auth=missing-key\n";

        var entries = new LogParsingService().GetLastEntries(audit, 10);

        Assert.Equal(2, entries.Count);
        Assert.Contains("auth=missing-key", entries[1].Message);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 5, DateTimeKind.Utc), entries[1].Timestamp);
        Assert.StartsWith("ip=10.0.0.2", entries[1].Message);
    }

    [Fact]
    public void Parser_Still_Splits_Sitefinity_Blocks_On_The_Separator()
    {
        var log = $"Timestamp: 2026-11-30 10:00:00\nMessage: first\n{Separator}\nTimestamp: 2026-11-30 10:01:00\nMessage: second\n{Separator}\n";

        var entries = new LogParsingService().GetLastEntries(log, 1);

        Assert.Single(entries);
        Assert.Equal("second", entries[0].Message);
    }

    [Fact]
    public async Task LocalSearch_Matches_After_Redaction_So_A_Secret_Cannot_Be_Probed()
    {
        await File.WriteAllTextAsync(Path.Combine(this._dir, "Error.log"),
            "Connecting with Server=db;Password=Hunter2;Database=Sf\nother line\n");
        var provider = new LocalLogProvider(this._dir);

        var probe = await provider.SearchAsync("Hunter2", 0, caseSensitive: false);
        var visible = await provider.SearchAsync("Connecting", 1, caseSensitive: false);

        Assert.Empty(probe);
        var hit = Assert.Single(visible);
        Assert.Contains("Password=[REDACTED]", hit.MatchedLine);
        Assert.DoesNotContain("Hunter2", hit.MatchedLine);
    }

    [Fact]
    public async Task LocalSearch_Redacts_Context_Lines_Around_A_Match()
    {
        await File.WriteAllTextAsync(Path.Combine(this._dir, "Error.log"),
            "before Password=Hunter2\nthe timeout happened\nafter AccountKey=abcdefghijklmnopqrstuvwxyz0123==\n");
        var provider = new LocalLogProvider(this._dir);

        var hit = Assert.Single(await provider.SearchAsync("timeout", 1, caseSensitive: false));

        Assert.Equal("before Password=[REDACTED]", Assert.Single(hit.ContextBefore));
        Assert.Contains("[REDACTED:azure-storage]", Assert.Single(hit.ContextAfter));
    }

    [Fact]
    public async Task LocalRead_Is_Redacted_And_Bounded_To_The_Tail()
    {
        var sb = new StringBuilder();

        for (var i = 0; i < 1000; i++)
        {
            sb.Append($"Timestamp: 2026-11-30 10:00:00\nMessage: entry {i}\n{Separator}\n");
        }

        sb.Append("Timestamp: 2026-11-30 11:00:00\nMessage: last Authorization: Basic YWRtaW46cGFzcw==\n");
        await File.WriteAllTextAsync(Path.Combine(this._dir, "Error.log"), sb.ToString());
        var provider = new LocalLogProvider(this._dir);

        var text = await provider.ReadFileAsync("Error.log", tailBytes: 2048);

        Assert.True(text.Length < 2048);
        Assert.DoesNotContain("entry 0\n", text);
        Assert.Contains("Basic [REDACTED:basic]", text);
        Assert.DoesNotContain("YWRtaW46cGFzcw", text);
    }
}
