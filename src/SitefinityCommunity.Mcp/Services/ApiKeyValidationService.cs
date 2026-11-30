using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using SitefinityCommunity.Mcp.Configuration;
using SitefinityCommunity.Mcp.Extensions;
using SitefinityCommunity.Mcp.Models;

namespace SitefinityCommunity.Mcp.Services;

/// <summary>
/// Outcome of calling <c>/RestApi/mcp/ping</c> on a Sitefinity environment to check the API key.
/// </summary>
public enum ApiKeyValidationResult
{
    /// <summary>Ping succeeded and the key matches Sitefinity's configured key.</summary>
    Valid,

    /// <summary>Sitefinity responded with 401/403 — the configured key does not match.</summary>
    InvalidKey,

    /// <summary>Sitefinity could not be reached, is still bootstrapping, or returned an unexpected response.</summary>
    Unreachable,

    /// <summary>
    /// The plugin's optional IP restriction refused this machine's address (HTTP 403, error code
    /// <c>IpNotAllowed</c>). The key was never checked. <see cref="IApiKeyValidationService.GetDenialMessage"/>
    /// carries the plugin's explanation, including the address it saw.
    /// </summary>
    IpDenied,

    /// <summary>
    /// The plugin is installed but switched off at runtime (Admin &gt; Advanced &gt; McpSettings &gt; Enabled).
    /// It answers 401 with "MCP endpoints are disabled.", which is not a key problem.
    /// </summary>
    Disabled,

    /// <summary>
    /// HTTP 429: the configured key is being rejected and the plugin has frozen this address after
    /// repeated failures. A correct key is still accepted immediately, so the fix is the key.
    /// </summary>
    Throttled
}

/// <summary>
/// Proactively validates that the MCP server's API key matches the one configured in Sitefinity
/// by probing <c>/RestApi/mcp/ping</c>. Results are cached per environment to avoid per-tool ping overhead.
/// </summary>
public interface IApiKeyValidationService
{
    /// <summary>
    /// Validates the API key for the given environment (or the current default) against Sitefinity.
    /// Returns a cached result when the previous check is still within its TTL.
    /// </summary>
    Task<ApiKeyValidationResult> ValidateAsync(string? environmentName = null, CancellationToken ct = default);

    /// <summary>
    /// Returns the per-capability roster the plugin reported on its last successful ping.
    /// Returns <c>null</c> when the roster is unknown — Sitefinity is unreachable, or the installed
    /// plugin predates the roster. Callers must treat null as "everything enabled".
    /// </summary>
    Task<FeatureRoster?> GetFeaturesAsync(string? environmentName = null, CancellationToken ct = default);

    /// <summary>
    /// Returns the plugin version reported on the last successful ping, or <c>null</c> when the site
    /// is unreachable or the installed plugin predates version reporting (any build before 3.6.0).
    /// </summary>
    Task<string?> GetPluginVersionAsync(string? environmentName = null, CancellationToken ct = default);

    /// <summary>
    /// Removes the cached validation result for the given environment (or default).
    /// Call this when a data request fails with HTML, indicating Sitefinity restarted
    /// and the previously cached "Valid" result is stale.
    /// </summary>
    void InvalidateCache(string? environmentName = null);

    /// <summary>
    /// The explanation from the last ping when it returned <see cref="ApiKeyValidationResult.IpDenied"/>,
    /// <see cref="ApiKeyValidationResult.Disabled"/> or <see cref="ApiKeyValidationResult.Throttled"/>,
    /// or <c>null</c>. Read from the cache only — call <see cref="ValidateAsync"/> first.
    /// </summary>
    string? GetDenialMessage(string? environmentName = null);
}

/// <summary>
/// Validates that the MCP server's API key matches Sitefinity's configured key
/// by calling the /RestApi/mcp/ping endpoint. Caches Valid/InvalidKey for 5 minutes
/// and Unreachable/IpDenied/Disabled/Throttled for 15 seconds per environment (each is usually fixed by
/// someone changing a setting, so it should clear quickly).
/// </summary>
public sealed class ApiKeyValidationService : IApiKeyValidationService
{
    private readonly IEnvironmentResolver _resolver;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ApiKeyValidationService> _logger;
    private readonly ConcurrentDictionary<string, (ApiKeyValidationResult Result, FeatureRoster? Features, string? PluginVersion, string? DenialMessage, DateTime ExpiresAt)> _cache = new();
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan UnreachableCacheDuration = TimeSpan.FromSeconds(15);

    public ApiKeyValidationService(
        IEnvironmentResolver resolver,
        IHttpClientFactory httpClientFactory,
        ILogger<ApiKeyValidationService> logger)
    {
        this._resolver = resolver;
        this._httpClientFactory = httpClientFactory;
        this._logger = logger;
    }

    public async Task<ApiKeyValidationResult> ValidateAsync(string? environmentName = null, CancellationToken ct = default)
    {
        var (name, config) = this._resolver.Resolve(environmentName);

        // Check cache first
        if (this._cache.TryGetValue(name, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
        {
            return cached.Result;
        }

        var (result, ping, denialMessage) = await PingAsync(config, ct);

        var ttl = result is ApiKeyValidationResult.Valid or ApiKeyValidationResult.InvalidKey
            ? CacheDuration
            : UnreachableCacheDuration;
        this._cache[name] = (result, ping?.Features, ping?.PluginVersion, denialMessage, DateTime.UtcNow.Add(ttl));

        return result;
    }

    public async Task<FeatureRoster?> GetFeaturesAsync(string? environmentName = null, CancellationToken ct = default)
    {
        // Reuses the validation cache, so the roster costs nothing beyond the ping the tool filter
        // already performs. A validation failure leaves Features null and the caller falls open.
        await this.ValidateAsync(environmentName, ct);

        var (name, _) = this._resolver.Resolve(environmentName);

        return this._cache.TryGetValue(name, out var cached) ? cached.Features : null;
    }

    public async Task<string?> GetPluginVersionAsync(string? environmentName = null, CancellationToken ct = default)
    {
        // Shares the validation cache, so the version handshake costs nothing beyond the ping the tool
        // filter already performs.
        await this.ValidateAsync(environmentName, ct);

        var (name, _) = this._resolver.Resolve(environmentName);

        return this._cache.TryGetValue(name, out var cached) ? cached.PluginVersion : null;
    }

    public string? GetDenialMessage(string? environmentName = null)
    {
        var (name, _) = this._resolver.Resolve(environmentName);

        return this._cache.TryGetValue(name, out var cached) ? cached.DenialMessage : null;
    }

    public void InvalidateCache(string? environmentName = null)
    {
        var (name, _) = this._resolver.Resolve(environmentName);
        this._cache.TryRemove(name, out _);
    }

    private async Task<(ApiKeyValidationResult Result, PingResponse? Ping, string? DenialMessage)> PingAsync(
        EnvironmentConfig config, CancellationToken ct)
    {
        try
        {
            var client = this._httpClientFactory.CreateClient("McpPing");
            client.BaseAddress = new Uri(config.Url.TrimEnd('/'));
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.Add("X-MCP-API-Key", config.SitefinityApiKey);

            var response = await client.GetAsync("/RestApi/mcp/ping?format=json", ct);

            if (response.IsSuccessStatusCode)
            {
                if (response.IsSitefinityBootstrapping())
                {
                    this._logger.LogDebug(
                        "Ping returned HTML or redirected to bootstrap page for {Url} — site is still starting",
                        config.Url);
                    return (ApiKeyValidationResult.Unreachable, null, null);
                }

                this._logger.LogDebug("API key validated for {Url}", config.Url);
                return (ApiKeyValidationResult.Valid, await ReadPingAsync(response, config, ct), null);
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter?.Delta;
                var wait = retry.HasValue ? $" for about {Math.Ceiling(retry.Value.TotalMinutes)} minute(s)" : string.Empty;
                this._logger.LogWarning("Throttled by {Url} after repeated API key failures", config.Url);

                return (ApiKeyValidationResult.Throttled, null,
                    "API key mismatch, and Sitefinity has temporarily frozen this machine's address" + wait +
                    " after repeated failed attempts (HTTP 429). Fix sitefinityApiKey in sitefinity-mcp.json to match " +
                    "Sitefinity Admin > Advanced > McpSettings > API Key; a correct key is accepted immediately, even while frozen.");
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized && await response.IsMcpDisabledAsync(ct))
            {
                this._logger.LogWarning("MCP endpoints are disabled on {Url}", config.Url);

                return (ApiKeyValidationResult.Disabled, null,
                    "The MCP endpoints are switched off on this site (Sitefinity Admin > Advanced > McpSettings > Enabled). " +
                    "Turn Enabled back on; if the site was started while it was off, recycle the app pool as well.");
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                var denial = await response.ReadIpDeniedMessageAsync(ct);

                if (denial is not null)
                {
                    this._logger.LogWarning("MCP access denied by the IP restriction on {Url}: {Message}", config.Url, denial);
                    return (ApiKeyValidationResult.IpDenied, null, denial);
                }
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                this._logger.LogWarning("API key rejected by {Url} (HTTP {StatusCode})", config.Url, (int)response.StatusCode);
                return (ApiKeyValidationResult.InvalidKey, null, null);
            }

            // Any other status (404, 500, etc.) — treat as unreachable
            this._logger.LogWarning("Unexpected response from {Url}/RestApi/mcp/ping: HTTP {StatusCode}", config.Url, (int)response.StatusCode);
            return (ApiKeyValidationResult.Unreachable, null, null);
        }
        catch (TaskCanceledException)
        {
            this._logger.LogWarning("API key validation timed out for {Url}", config.Url);
            return (ApiKeyValidationResult.Unreachable, null, null);
        }
        catch (HttpRequestException ex)
        {
            this._logger.LogWarning(ex, "Could not reach {Url} for API key validation", config.Url);
            return (ApiKeyValidationResult.Unreachable, null, null);
        }
    }

    /// <summary>
    /// Reads the capability roster and the plugin version out of a successful ping. Plugin builds
    /// before 3.5.0 omit the roster and builds before 3.6.0 omit the version; a missing or unparsable
    /// body returns null, which every caller treats as "all enabled, version unknown".
    /// </summary>
    private async Task<PingResponse?> ReadPingAsync(
        HttpResponseMessage response, EnvironmentConfig config, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<PingResponse>(SitefinityJsonOptions.Default, ct);
        }
        catch (Exception ex)
        {
            this._logger.LogDebug(ex, "Could not read the MCP feature roster from {Url}; assuming all capabilities enabled", config.Url);
            return null;
        }
    }
}
