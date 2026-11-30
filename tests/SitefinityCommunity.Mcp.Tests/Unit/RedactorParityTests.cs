using SitefinityCommunity.Mcp.Security;
using SitefinityCommunity.Mcp.SitefinityPlugin;

namespace SitefinityCommunity.Mcp.Tests.Unit;

/// <summary>
/// The server-side SecretRedactor and the plugin-side McpSecretRedactor are hand-maintained mirrors.
/// These tests pin the newer patterns and prove both sides produce identical output.
/// </summary>
[Trait("Category", "Unit")]
public sealed class RedactorParityTests
{
    public static TheoryData<string> Samples => new()
    {
        "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJhYmMifQ.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c",
        "Authorization: Bearer abcdefghijklmnopqrstuvwxyz0123456789",
        "Authorization: Basic YWRtaW46cGFzcw==",
        "Basic information about the page",
        "X-MCP-API-Key: 7f3c9a2b1d4e",
        "x-api-key=supersecretvalue",
        "Endpoint=sb://ns.servicebus.windows.net/;SharedAccessKeyName=Root;SharedAccessKey=abc123+/def=;EntityPath=q",
        "https://acct.blob.core.windows.net/c/f.pdf?sv=2022-11-02&sig=AbCdEf%2Bgh%3D&se=2026",
        "GET /api/data?apikey=12345abcde&page=2",
        "/callback?code=oauthcode123&state=xyz",
        "{\"clientSecret\":\"s3cr3t\",\"name\":\"widget\"}",
        "{\"apiKey\": \"abc\\\"def\", \"title\": \"Hello\"}",
        "Server=db;Password=\"my pass word\";Database=Sf",
        "Server=db;User ID=admin;Password=Hunter2;Database=Sf",
        "-----BEGIN RSA PRIVATE KEY-----\nMIIEow\nIBAAK\n-----END RSA PRIVATE KEY----- after",
        "-----BEGIN PRIVATE KEY-----\nMIIEow unterminated",
        "AKIAIOSFODNN7EXAMPLE",
        "InstrumentationKey=00000000-0000-0000-0000-000000000000",
        "Plain text with nothing secret, a /page/path?id=5 and a Guid 6f1c2d3e-4b5a-6978-8a9b-0c1d2e3f4a5b",
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void Server_And_Plugin_Redactors_Agree(string input)
    {
        Assert.Equal(SecretRedactor.Redact(input), McpSecretRedactor.Redact(input));
    }

    [Theory]
    [InlineData("password")]
    [InlineData("SmtpPassword")]
    [InlineData("clientSecret")]
    [InlineData("Title")]
    [InlineData("ApiKey")]
    [InlineData("AppKey")]
    public void Server_And_Plugin_DenyLists_Agree(string key)
    {
        Assert.Equal(SecretRedactor.IsDeniedKey(key), McpSecretRedactor.IsDeniedKey(key));
    }

    [Theory]
    [InlineData("AppKey")]   // ExternalSso widgets carry one (found on a live Medportal page)
    [InlineData("app_key")]
    [InlineData("ClientSecret")]
    public void Credential_Named_Widget_Properties_Are_Denied(string key)
    {
        Assert.True(SecretRedactor.IsDeniedKey(key));
    }

    [Theory]
    [InlineData("Authorization: Basic YWRtaW46cGFzcw==", "YWRtaW46cGFzcw")]
    [InlineData("X-MCP-API-Key: 7f3c9a2b1d4e", "7f3c9a2b1d4e")]
    [InlineData("Endpoint=sb://x/;SharedAccessKey=abc123+/def=;EntityPath=q", "abc123")]
    [InlineData("https://a.blob.core.windows.net/c/f.pdf?sv=1&sig=AbCdEf%2Bgh%3D&se=2026", "AbCdEf")]
    [InlineData("GET /api/data?apikey=12345abcde&page=2", "12345abcde")]
    [InlineData("{\"clientSecret\":\"s3cr3t\",\"name\":\"widget\"}", "s3cr3t")]
    [InlineData("Server=db;Password=\"my pass word\";Database=Sf", "my pass word")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIEow\nIBAAK\n-----END RSA PRIVATE KEY-----", "MIIEow")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nMIIEow unterminated", "MIIEow")]
    public void Redacts_New_Credential_Shapes(string input, string secret)
    {
        var result = SecretRedactor.Redact(input);

        Assert.DoesNotContain(secret, result);
        Assert.Contains("[REDACTED", result);
    }

    [Theory]
    [InlineData("Basic information about the page")]
    [InlineData("See /page/path?id=5&sort=asc for details")]
    [InlineData("{\"name\":\"widget\",\"title\":\"Hello\"}")]
    public void Leaves_Ordinary_Text_Alone(string input)
    {
        Assert.Equal(input, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Keeps_NonSecret_Neighbours_Of_A_Redacted_Query_Param()
    {
        var result = SecretRedactor.Redact("GET /api/data?apikey=12345abcde&page=2");

        Assert.Equal("GET /api/data?apikey=[REDACTED]&page=2", result);
    }
}
