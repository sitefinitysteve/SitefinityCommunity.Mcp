using System.Net.Http.Json;
using SitefinityCommunity.Mcp.Models;
using SitefinityCommunity.Mcp.Services;

namespace SitefinityCommunity.Mcp.Extensions;

/// <summary>
/// Extension methods for detecting Sitefinity bootstrap redirects in HTTP responses.
/// Sitefinity redirects ALL requests to /sitefinity/status while bootstrapping,
/// returning HTML instead of the expected JSON. These helpers consolidate detection logic.
/// </summary>
public static class HttpResponseMessageExtensions
{
    /// <summary>
    /// Returns true if the response Content-Type is HTML (text/html).
    /// </summary>
    public static bool IsHtmlResponse(this HttpResponseMessage response)
    {
        var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        return contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns true if the HttpClient auto-followed a redirect to /sitefinity/status
    /// (the Sitefinity bootstrap loading page).
    /// </summary>
    public static bool IsBootstrapRedirect(this HttpResponseMessage response)
    {
        var finalUrl = response.RequestMessage?.RequestUri?.AbsolutePath ?? string.Empty;
        return finalUrl.Contains("/sitefinity/status", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns true if the response indicates Sitefinity is still bootstrapping —
    /// either a redirect to /sitefinity/status or an HTML response where JSON was expected.
    /// </summary>
    public static bool IsSitefinityBootstrapping(this HttpResponseMessage response)
    {
        return response.IsBootstrapRedirect() || response.IsHtmlResponse();
    }

    /// <summary>
    /// Throws <see cref="SitefinityBootstrappingException"/> if the response indicates
    /// Sitefinity is bootstrapping. Call after <see cref="HttpResponseMessage.EnsureSuccessStatusCode"/>
    /// on any endpoint that expects JSON.
    /// </summary>
    public static void EnsureNotBootstrapping(this HttpResponseMessage response)
    {
        if (response.IsSitefinityBootstrapping())
        {
            throw new SitefinityBootstrappingException();
        }
    }

    /// <summary>
    /// Turns the plugin's capability-disabled 403 into a
    /// <see cref="SitefinityCapabilityDisabledException"/> carrying the same friendly message the
    /// tool filter uses. Call this <em>before</em>
    /// <see cref="HttpResponseMessage.EnsureSuccessStatusCode"/>, which would otherwise raise a
    /// bare "403 Forbidden".
    /// <para>
    /// Any other 403 (a genuine authorization failure) is left alone for
    /// <c>EnsureSuccessStatusCode</c> to report.
    /// </para>
    /// </summary>
    /// <param name="response">Response from a Sitefinity MCP endpoint.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task EnsureCapabilityEnabledAsync(
        this HttpResponseMessage response, CancellationToken ct = default)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Forbidden || response.IsHtmlResponse())
        {
            return;
        }

        var body = await ReadForbiddenBodyAsync(response, ct);

        // The IP restriction can be switched on mid-session, after the ping cached "valid".
        var ipDenial = BuildIpDeniedMessage(body);

        if (ipDenial is not null)
        {
            throw new SitefinityCapabilityDisabledException(IpRestrictionCapability, ipDenial);
        }

        var capability = body?.Disabled;

        // ServiceStack may wrap the DTO in its ResponseStatus envelope instead of serializing it
        // raw (observed live on Sitefinity 15.4) — recover the capability name from the message.
        if (string.IsNullOrWhiteSpace(capability)
            && string.Equals(body?.ResponseStatus?.ErrorCode, "CapabilityDisabled", StringComparison.OrdinalIgnoreCase))
        {
            var message = body!.ResponseStatus!.Message ?? string.Empty;
            capability = CapabilityFromMessage(message);

            if (capability is null)
            {
                // Unrecognised wording: the plugin's own message is more useful than a guessed path.
                throw new SitefinityCapabilityDisabledException("requested", message);
            }
        }

        if (string.IsNullOrWhiteSpace(capability))
        {
            return;
        }

        throw new SitefinityCapabilityDisabledException(
            capability,
            CapabilityGate.BuildDisabledMessage(capability));
    }

    /// <summary>
    /// Maps the plugin's enveloped 403 message back to a capability name. The two sub-capabilities
    /// (form responses, excluded config sections) word their message differently from the tool-group
    /// toggles, so each needs its own recognizer.
    /// </summary>
    /// <param name="message">ResponseStatus.Message from the plugin.</param>
    internal static string? CapabilityFromMessage(string message)
    {
        var match = System.Text.RegularExpressions.Regex.Match(message, "'([A-Za-z]+)' capability");

        if (match.Success)
        {
            return match.Groups[1].Value;
        }

        if (message.StartsWith("Form responses are disabled", StringComparison.OrdinalIgnoreCase))
        {
            return "FormsResponses";
        }

        if (message.StartsWith("Configuration section '", StringComparison.OrdinalIgnoreCase)
            && message.Contains("hidden", StringComparison.OrdinalIgnoreCase))
        {
            return "ConfigSection";
        }

        return null;
    }

    /// <summary>
    /// Capability name reported on a <see cref="SitefinityCapabilityDisabledException"/> raised by the
    /// plugin's IP restriction. Not a roster entry — the restriction gates who may call, not a tool group.
    /// </summary>
    public const string IpRestrictionCapability = "IpRestriction";

    /// <summary>
    /// True when a 401 is the plugin's runtime "switched off" answer (<c>McpSettings &gt; Enabled</c> is
    /// false) rather than a rejected key. The plugin throws <c>UnauthorizedAccessException("MCP endpoints
    /// are disabled.")</c>, which ServiceStack renders as a 401 whose body carries that message. Never throws.
    /// </summary>
    /// <param name="response">Response from a Sitefinity MCP endpoint.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task<bool> IsMcpDisabledAsync(this HttpResponseMessage response, CancellationToken ct = default)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized || response.IsHtmlResponse())
        {
            return false;
        }

        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            return body.Contains("MCP endpoints are disabled", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// When the response is the plugin's IP-restriction 403, returns an actionable message naming the
    /// address the plugin saw; otherwise <c>null</c>. Never throws.
    /// </summary>
    /// <param name="response">Response from a Sitefinity MCP endpoint.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task<string?> ReadIpDeniedMessageAsync(
        this HttpResponseMessage response, CancellationToken ct = default)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Forbidden || response.IsHtmlResponse())
        {
            return null;
        }

        return BuildIpDeniedMessage(await ReadForbiddenBodyAsync(response, ct));
    }

    private static async Task<CapabilityDisabledBody?> ReadForbiddenBodyAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<CapabilityDisabledBody>(SitefinityJsonOptions.Default, ct);
        }
        catch (Exception)
        {
            // Not a structured 403 body — the caller falls back to normal status handling.
            return null;
        }
    }

    /// <summary>
    /// Builds the user-facing message for an IP-restriction 403, or returns <c>null</c> for any other body.
    /// </summary>
    /// <param name="body">Parsed 403 body, or null.</param>
    internal static string? BuildIpDeniedMessage(CapabilityDisabledBody? body)
    {
        if (body is null)
        {
            return null;
        }

        var isIpDenial = string.Equals(body.Denied, "ip", StringComparison.OrdinalIgnoreCase)
            || string.Equals(body.ResponseStatus?.ErrorCode, "IpNotAllowed", StringComparison.OrdinalIgnoreCase);

        if (!isIpDenial)
        {
            return null;
        }

        // ServiceStack may serialize the raw DTO or wrap it in ResponseStatus (seen live on 15.4).
        var detail = !string.IsNullOrWhiteSpace(body.ResponseStatus?.Message)
            ? body.ResponseStatus!.Message!
            : $"Address seen by the site: {body.ClientIp ?? "unknown"}. {body.Reason}".Trim();

        return "MCP access denied by the Sitefinity IP restriction. " + detail + " " +
               "To fix: add this machine's public address (or its range) to Sitefinity Admin > Advanced > " +
               "McpSettings > IP Restrictions > Allowed IP Ranges. If the site sits behind a reverse proxy, " +
               "load balancer or CDN, also list that proxy in Trusted Proxies so the real client address is used.";
    }
}
