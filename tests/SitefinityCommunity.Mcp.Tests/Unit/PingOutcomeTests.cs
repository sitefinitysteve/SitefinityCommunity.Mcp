using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SitefinityCommunity.Mcp.Configuration;
using SitefinityCommunity.Mcp.Extensions;
using SitefinityCommunity.Mcp.Services;
using SitefinityCommunity.Mcp.Tests.Helpers;

namespace SitefinityCommunity.Mcp.Tests.Unit;

/// <summary>
/// A disabled plugin and a throttled address used to both surface as "API key mismatch" (or a 90s
/// readiness wait). Each now has its own outcome and an actionable message.
/// </summary>
[Trait("Category", "Unit")]
public sealed class PingOutcomeTests
{
    private static ApiKeyValidationService CreateValidator(string body, HttpStatusCode status)
    {
        var config = new SitefinityMcpConfig
        {
            DefaultEnvironment = "dev",
            Environments = new Dictionary<string, EnvironmentConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["dev"] = new EnvironmentConfig { Url = "https://test.example.com", SitefinityApiKey = "test-key" }
            }
        };

        var handler = new MockHttpMessageHandler(body, status);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler));

        return new ApiKeyValidationService(new EnvironmentResolver(config), factory, NullLogger<ApiKeyValidationService>.Instance);
    }

    [Fact]
    public async Task Disabled_Plugin_Is_Not_Reported_As_A_Key_Mismatch()
    {
        var validator = CreateValidator(
            """{"ResponseStatus":{"ErrorCode":"UnauthorizedAccessException","Message":"MCP endpoints are disabled."}}""",
            HttpStatusCode.Unauthorized);

        var result = await validator.ValidateAsync();

        Assert.Equal(ApiKeyValidationResult.Disabled, result);
        Assert.Contains("McpSettings > Enabled", validator.GetDenialMessage());
    }

    [Fact]
    public async Task Plain_401_Is_Still_A_Key_Mismatch()
    {
        var validator = CreateValidator(
            """{"ResponseStatus":{"ErrorCode":"UnauthorizedAccessException","Message":"Invalid or missing API key."}}""",
            HttpStatusCode.Unauthorized);

        Assert.Equal(ApiKeyValidationResult.InvalidKey, await validator.ValidateAsync());
    }

    [Fact]
    public async Task Http429_Is_Throttled_Not_Unreachable()
    {
        var validator = CreateValidator("""{"ResponseStatus":{"Message":"too many failed authentication attempts"}}""", HttpStatusCode.TooManyRequests);

        var result = await validator.ValidateAsync();

        Assert.Equal(ApiKeyValidationResult.Throttled, result);
        Assert.Contains("sitefinityApiKey", validator.GetDenialMessage());
    }

    [Theory]
    [InlineData("Form responses are disabled. Disabled by the administrator. Form definitions remain available.", "Forms > Allow Responses")]
    [InlineData("Configuration section 'SecurityConfig' is hidden by the administrator (McpSettings > Config Reader > Excluded Sections).", "Config Reader > Excluded Sections")]
    [InlineData("The 'Forms' capability is disabled. Disabled by the administrator.", "McpSettings > Forms")]
    public async Task Enveloped_SubCapability_403_Names_The_Right_Setting(string message, string expectedPath)
    {
        var json = "{\"ResponseStatus\":{\"ErrorCode\":\"CapabilityDisabled\",\"Message\":\"" + message + "\"}}";
        using var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };

        var ex = await Assert.ThrowsAsync<SitefinityCapabilityDisabledException>(() => response.EnsureCapabilityEnabledAsync());

        Assert.Contains(expectedPath, ex.Message);
        Assert.DoesNotContain("> requested", ex.Message);
    }

    [Fact]
    public async Task Missing_List_Route_Explains_The_Plugin_Is_Out_Of_Date()
    {
        var config = new SitefinityMcpConfig
        {
            DefaultEnvironment = "dev",
            Environments = new Dictionary<string, EnvironmentConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["dev"] = new EnvironmentConfig { Url = "https://test.example.com", SitefinityApiKey = "test-key" }
            }
        };
        var handler = new MockHttpMessageHandler("<html>Not Found</html>", HttpStatusCode.NotFound, "text/html");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler));
        var service = new SitefinityMetadataService(new EnvironmentResolver(config), factory);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => service.ListFormsAsync());

        Assert.Contains("/RestApi/mcp/forms", ex.Message);
        Assert.Contains("sitefinity-comm-mcp update-plugin", ex.Message);
    }

    [Fact]
    public void ToolErrors_Lets_Only_Filter_Handled_Exceptions_Escape()
    {
        Assert.True(ToolErrors.IsHandledByFilter(new SitefinityBootstrappingException("starting")));
        Assert.True(ToolErrors.IsHandledByFilter(new SitefinityCapabilityDisabledException("Forms", "off")));
        Assert.False(ToolErrors.IsHandledByFilter(new InvalidOperationException("boom")));
    }
}
