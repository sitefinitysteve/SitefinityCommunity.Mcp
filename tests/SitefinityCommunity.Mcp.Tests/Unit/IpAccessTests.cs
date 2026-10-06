using System.Net;
using System.Text;
using SitefinityCommunity.Mcp.Extensions;
using SitefinityCommunity.Mcp.SitefinityPlugin;

namespace SitefinityCommunity.Mcp.Tests.Unit;

/// <summary>
/// The plugin's optional IP restriction (McpIpAccess), compiled in from the plugin source, plus the MCP
/// server's handling of the 403 it produces.
/// </summary>
[Trait("Category", "Unit")]
public sealed class IpAccessTests
{
    // ── Off by default ───────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankAllowList_AdmitsEveryone(string? allowed)
    {
        var result = McpIpAccess.Evaluate(allowed!, null!, "198.51.100.9", null!);

        Assert.True(result.Allowed);
        Assert.Equal("198.51.100.9", result.ClientIp);
    }

    // ── Matching ─────────────────────────────────────────────────

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    [InlineData("10.0.0.0/8", "10.255.1.2", true)]
    [InlineData("10.0.0.0/8", "11.0.0.1", false)]
    [InlineData("192.168.1.0/24", "192.168.1.255", true)]
    [InlineData("192.168.1.0/24", "192.168.2.0", false)]
    [InlineData("172.16.0.0/12", "172.31.255.255", true)]
    [InlineData("172.16.0.0/12", "172.32.0.0", false)]
    [InlineData("0.0.0.0/0", "8.8.8.8", true)]
    [InlineData("10.0.0.5/8", "10.9.9.9", true)] // host bits are masked off
    [InlineData("2001:db8::/32", "2001:db8:abcd::1", true)]
    [InlineData("2001:db8::/32", "2001:db9::1", false)]
    [InlineData("::1", "::1", true)]
    [InlineData("[::1]", "::1", true)]
    [InlineData("10.0.0.0/8", "::ffff:10.1.2.3", true)] // IPv4-mapped client
    [InlineData("::ffff:10.0.0.0/104", "10.1.2.3", true)] // IPv4-mapped range
    [InlineData("10.0.0.0/8", "2001:db8::1", false)] // families never cross-match
    public void Ranges_MatchAsExpected(string allowed, string client, bool expected)
    {
        Assert.Equal(expected, McpIpAccess.Evaluate(allowed, null!, client, null!).Allowed);
    }

    [Fact]
    public void Separators_CommaSemicolonAndWhitespace_AllWork()
    {
        const string allowed = "203.0.113.7;10.0.0.0/8\n2001:db8::/32  192.168.0.1";

        Assert.True(McpIpAccess.Evaluate(allowed, null!, "192.168.0.1", null!).Allowed);
        Assert.True(McpIpAccess.Evaluate(allowed, null!, "2001:db8::5", null!).Allowed);
        Assert.False(McpIpAccess.Evaluate(allowed, null!, "192.168.0.2", null!).Allowed);
    }

    [Fact]
    public void DeniedResult_NamesTheClientAddress()
    {
        var result = McpIpAccess.Evaluate("10.0.0.0/8", null!, "198.51.100.9", null!);

        Assert.False(result.Allowed);
        Assert.Equal("198.51.100.9", result.ClientIp);
        Assert.Contains("198.51.100.9", result.Reason);
    }

    // ── Fails closed ─────────────────────────────────────────────

    [Theory]
    [InlineData("not-an-ip")]
    [InlineData("10.0.0.0/33")]
    [InlineData("10.0.0.0/-1")]
    [InlineData("2001:db8::/129")]
    [InlineData("300.1.1.1, garbage, 10.0.0.0/x")]
    [InlineData(" , ; \n")] // non-blank with nothing in it: a restriction was asked for
    [InlineData("10/8")] // TryParse would read 0.0.0.10 and mask it to 0.0.0.0/8
    [InlineData("0x0a000001")]
    [InlineData("010.0.0.1")] // octal: TryParse would read 8.0.0.1
    [InlineData("10.0.1")]
    public void SetButNothingValid_DeniesEveryone(string allowed)
    {
        var result = McpIpAccess.Evaluate(allowed, null!, "10.0.0.1", null!);

        Assert.False(result.Allowed);
        Assert.Contains("no valid", result.Reason);
    }

    [Fact]
    public void InvalidTokens_AreSkipped_NeverWidenTheList()
    {
        var list = McpIpRangeList.Parse("garbage, 10.0.0.0/8, 1.2.3.4/99");

        Assert.Equal(1, list.Count);
        Assert.Equal(new[] { "garbage", "1.2.3.4/99" }, list.InvalidTokens);
        Assert.False(McpIpAccess.Evaluate("garbage, 10.0.0.0/8", null!, "1.2.3.4", null!).Allowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("")]
    public void UnparsableClient_IsDenied_WhenRestricted(string? direct)
    {
        Assert.False(McpIpAccess.Evaluate("0.0.0.0/0", null!, direct!, null!).Allowed);
    }

    // ── X-Forwarded-For and trusted proxies ──────────────────────

    [Fact]
    public void ForwardedFor_IsIgnored_WithoutTrustedProxies()
    {
        // A caller cannot talk its way in by claiming an allowed address.
        var result = McpIpAccess.Evaluate("203.0.113.7", null!, "198.51.100.9", "203.0.113.7");

        Assert.False(result.Allowed);
        Assert.Equal("198.51.100.9", result.ClientIp);
    }

    [Fact]
    public void ForwardedFor_IsIgnored_WhenDirectPeerIsNotATrustedProxy()
    {
        var result = McpIpAccess.Evaluate("203.0.113.7", "10.0.0.0/8", "198.51.100.9", "203.0.113.7");

        Assert.False(result.Allowed);
        Assert.Equal("198.51.100.9", result.ClientIp);
    }

    [Fact]
    public void TrustedProxy_UsesTheRightmostUntrustedHop()
    {
        // Client 203.0.113.7 -> CDN edge 10.1.1.1 -> load balancer 10.2.2.2 -> IIS.
        var result = McpIpAccess.Evaluate("203.0.113.7", "10.0.0.0/8", "10.2.2.2", "203.0.113.7, 10.1.1.1");

        Assert.True(result.Allowed);
        Assert.Equal("203.0.113.7", result.ClientIp);
    }

    [Fact]
    public void TrustedProxy_SpoofedLeftmostEntry_DoesNotWin()
    {
        // The attacker (198.51.100.9) prepends an allowed address; the proxy appends the real one.
        var result = McpIpAccess.Evaluate("203.0.113.7", "10.0.0.0/8", "10.2.2.2", "203.0.113.7, 198.51.100.9");

        Assert.False(result.Allowed);
        Assert.Equal("198.51.100.9", result.ClientIp);
    }

    [Fact]
    public void TrustedProxy_GarbledHop_StopsAtTheProxy_AndIsDenied()
    {
        var result = McpIpAccess.Evaluate("203.0.113.7", "10.0.0.0/8", "10.2.2.2", "203.0.113.7, unknown");

        Assert.False(result.Allowed);
        Assert.Equal("10.2.2.2", result.ClientIp);
    }

    [Theory]
    [InlineData("203.0.113.7, unknown")] // garbled hop
    [InlineData("10.1.1.1, 10.3.3.3")] // every hop is a trusted proxy: no client was named
    [InlineData("203.0.113.7, 0x0a000001")] // a legacy spelling is garbled, not 10.0.0.1
    public void UnresolvedChain_IsDenied_EvenWhenTheProxyIsAllowed(string forwardedFor)
    {
        // The proxy range is both trusted AND allowed: judging the proxy's own address would admit
        // anyone behind it.
        var result = McpIpAccess.Evaluate("10.0.0.0/8", "10.0.0.0/8", "10.2.2.2", forwardedFor);

        Assert.False(result.Allowed);
        Assert.Contains("could not be resolved", result.Reason);
    }

    [Fact]
    public void HopLimit_IsDenied_EvenWhenTheProxyIsAllowed()
    {
        var hops = "203.0.113.7, " + string.Join(", ", Enumerable.Repeat("10.9.9.9", McpIpAccess.MaxForwardedHops + 5));

        Assert.False(McpIpAccess.Evaluate("10.0.0.0/8", "10.0.0.0/8", "10.2.2.2", hops).Allowed);
    }

    [Fact]
    public void TrustedRangeHost_WithNoForwardedHeader_IsJudgedAsADirectClient()
    {
        // A proxy always appends X-Forwarded-For, so no header means a direct connection.
        Assert.True(McpIpAccess.Evaluate("10.0.0.0/8", "10.0.0.0/8", "10.2.2.2", null!).Allowed);
        Assert.False(McpIpAccess.Evaluate("203.0.113.0/24", "10.0.0.0/8", "10.2.2.2", null!).Allowed);
    }

    [Theory]
    [InlineData("203.0.113.7:51234")]
    [InlineData("[2001:db8::7]:443")]
    [InlineData(" \"203.0.113.7\" ")]
    public void ForwardedEntries_WithPortsOrQuotes_Parse(string hop)
    {
        var client = McpIpAccess.ResolveClientIp("10.2.2.2", hop, McpIpRangeList.Parse("10.0.0.0/8"));

        Assert.NotNull(client);
        Assert.True(McpIpRangeList.Parse("203.0.113.7, 2001:db8::7").Contains(client));
    }

    [Fact]
    public void TrustedProxies_AlsoFeedTheThrottleKey_WithoutAnAllowList()
    {
        // Allowed IP Ranges blank: everyone is admitted, but the resolved client is still reported so
        // the throttle can bucket per real client behind a proxy.
        var result = McpIpAccess.Evaluate(null!, "10.0.0.0/8", "10.2.2.2", "203.0.113.7");

        Assert.True(result.Allowed);
        Assert.Equal("203.0.113.7", result.ClientIp);
    }

    [Fact]
    public void ForwardedWalk_IsBounded()
    {
        var hops = string.Join(", ", Enumerable.Repeat("10.9.9.9", 100)) + ", 10.8.8.8";
        var client = McpIpAccess.ResolveClientIp("10.2.2.2", "203.0.113.7, " + hops, McpIpRangeList.Parse("10.0.0.0/8"));

        // Gave up inside the trusted chain after MaxForwardedHops rather than walking 100 entries.
        Assert.NotNull(client);
        Assert.True(McpIpRangeList.Parse("10.0.0.0/8").Contains(client));
    }

    // ── MCP server side ──────────────────────────────────────────

    [Fact]
    public async Task Server_RecognizesWrappedIpDenial()
    {
        var response = Forbidden("""{"ResponseStatus":{"ErrorCode":"IpNotAllowed","Message":"MCP access denied for address 198.51.100.9. Address 198.51.100.9 is not in Allowed IP Ranges."}}""");

        var message = await response.ReadIpDeniedMessageAsync();

        Assert.NotNull(message);
        Assert.Contains("198.51.100.9", message);
        Assert.Contains("Allowed IP Ranges", message);
    }

    [Fact]
    public async Task Server_RecognizesRawIpDenial()
    {
        var response = Forbidden("""{"Denied":"ip","ClientIp":"198.51.100.9","Reason":"Address 198.51.100.9 is not in Allowed IP Ranges."}""");

        var message = await response.ReadIpDeniedMessageAsync();

        Assert.NotNull(message);
        Assert.Contains("198.51.100.9", message);
    }

    [Fact]
    public async Task Server_CapabilityDenial_IsNotMistakenForAnIpDenial()
    {
        var response = Forbidden("""{"Disabled":"Forms","Reason":"Disabled by the administrator."}""");

        Assert.Null(await response.ReadIpDeniedMessageAsync());
    }

    [Fact]
    public async Task Server_IpDenialOnADataCall_SurfacesAsAFriendlyError()
    {
        var response = Forbidden("""{"ResponseStatus":{"ErrorCode":"IpNotAllowed","Message":"MCP access denied for address 198.51.100.9."}}""");

        var ex = await Assert.ThrowsAsync<SitefinityCapabilityDisabledException>(() => response.EnsureCapabilityEnabledAsync());

        Assert.Equal(HttpResponseMessageExtensions.IpRestrictionCapability, ex.Capability);
        Assert.Contains("198.51.100.9", ex.Message);
    }

    private static HttpResponseMessage Forbidden(string json) =>
        new(HttpStatusCode.Forbidden) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
