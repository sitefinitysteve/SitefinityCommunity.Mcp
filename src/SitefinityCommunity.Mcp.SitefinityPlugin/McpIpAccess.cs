// ============================================================================
// SitefinityCommunity.Mcp - Sitefinity Plugin
// Drop this file into your Sitefinity web app project.
//
// Deliberately has NO Sitefinity or ServiceStack references: the MCP test
// project links this file directly so the IP rules are unit-tested without a
// Sitefinity runtime.
// ============================================================================

#if NET
// Only the MCP test project (nullable enabled) defines NET; .NET Framework builds skip this block.
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    /// <summary>
    /// A parsed list of IP addresses and CIDR ranges, e.g. <c>10.0.0.0/8, 203.0.113.7, 2001:db8::/32</c>.
    /// <para>
    /// Separators are commas, semicolons or any whitespace (one per line is fine). A bare address is a
    /// single-host range. A range whose address has host bits set (<c>10.0.0.5/8</c>) is masked to its
    /// network. IPv4-mapped IPv6 (<c>::ffff:10.0.0.5</c>) is normalized to IPv4 on both sides of the
    /// comparison, so it matches the IPv4 entry. IPv4 must be four plain decimal octets: the legacy forms
    /// <c>IPAddress.TryParse</c> also accepts (<c>10</c>, hex, octal <c>010.0.0.1</c>) are rejected, because
    /// they silently mean a different address than the one typed. Malformed tokens are skipped and reported in
    /// <see cref="InvalidTokens"/>; they never widen the list.
    /// </para>
    /// </summary>
    public sealed class McpIpRangeList
    {
        private static readonly char[] Separators = { ',', ';', ' ', '\t', '\r', '\n' };

        private readonly List<IpRange> ranges = new List<IpRange>();

        private readonly List<string> invalidTokens = new List<string>();

        private McpIpRangeList()
        {
        }

        /// <summary>
        /// Parses a configuration value. Never throws: a null or blank value yields an empty list.
        /// </summary>
        /// <param name="spec">Separator-delimited addresses and CIDR ranges.</param>
        public static McpIpRangeList Parse(string spec)
        {
            var list = new McpIpRangeList();

            if (string.IsNullOrWhiteSpace(spec))
            {
                return list;
            }

            // Set from the raw value, not from the tokens found: " , ; " is non-blank, so a restriction
            // was asked for, and with nothing valid in it every request must be refused.
            list.HasTokens = true;

            foreach (var raw in spec.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                var token = raw.Trim();

                if (token.Length == 0)
                {
                    continue;
                }

                IpRange range;

                if (IpRange.TryParse(token, out range))
                {
                    list.ranges.Add(range);
                }
                else
                {
                    list.invalidTokens.Add(token);
                }
            }

            return list;
        }

        /// <summary>
        /// Whether the address falls inside any range. A null address never matches.
        /// </summary>
        /// <param name="address">Address to test.</param>
        public bool Contains(IPAddress address)
        {
            if (address == null)
            {
                return false;
            }

            var normalized = McpIpAccess.Normalize(address);

            foreach (var range in this.ranges)
            {
                if (range.Contains(normalized))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the configuration value was non-blank, whether or not anything in it parsed.</summary>
        public bool HasTokens { get; private set; }

        /// <summary>Number of ranges that parsed successfully.</summary>
        public int Count
        {
            get { return this.ranges.Count; }
        }

        /// <summary>Tokens that could not be parsed as an address or CIDR range.</summary>
        public IList<string> InvalidTokens
        {
            get { return this.invalidTokens; }
        }

        /// <summary>One network: base address bytes plus prefix length.</summary>
        private struct IpRange
        {
            private readonly byte[] network;

            private readonly int prefixLength;

            private IpRange(byte[] network, int prefixLength)
            {
                this.network = network;
                this.prefixLength = prefixLength;
            }

            public static bool TryParse(string token, out IpRange range)
            {
                range = default(IpRange);

                var slash = token.IndexOf('/');
                var addressPart = slash < 0 ? token : token.Substring(0, slash);

                IPAddress address;

                // Bare "[::1]" is accepted for symmetry with how IPv6 hosts are usually written.
                if (addressPart.StartsWith("[", StringComparison.Ordinal) && addressPart.EndsWith("]", StringComparison.Ordinal))
                {
                    addressPart = addressPart.Substring(1, addressPart.Length - 2);
                }

                if (!McpIpAccess.TryParseStrict(addressPart, out address))
                {
                    return false;
                }

                var wasMapped = address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv4MappedToIPv6;
                address = McpIpAccess.Normalize(address);

                var bytes = address.GetAddressBytes();
                var maxPrefix = bytes.Length * 8;
                var prefix = maxPrefix;

                if (slash >= 0)
                {
                    var prefixText = token.Substring(slash + 1);

                    if (!int.TryParse(prefixText, NumberStyles.None, CultureInfo.InvariantCulture, out prefix))
                    {
                        return false;
                    }

                    // "::ffff:10.0.0.0/104" is the mapped spelling of 10.0.0.0/8.
                    if (wasMapped)
                    {
                        prefix -= 96;
                    }

                    if (prefix < 0 || prefix > maxPrefix)
                    {
                        return false;
                    }
                }

                range = new IpRange(Mask(bytes, prefix), prefix);
                return true;
            }

            public bool Contains(IPAddress address)
            {
                var bytes = address.GetAddressBytes();

                if (bytes.Length != this.network.Length)
                {
                    return false;
                }

                var masked = Mask(bytes, this.prefixLength);

                for (var i = 0; i < masked.Length; i++)
                {
                    if (masked[i] != this.network[i])
                    {
                        return false;
                    }
                }

                return true;
            }

            private static byte[] Mask(byte[] bytes, int prefixLength)
            {
                var result = new byte[bytes.Length];

                for (var i = 0; i < bytes.Length; i++)
                {
                    var bitsInByte = prefixLength - (i * 8);

                    if (bitsInByte >= 8)
                    {
                        result[i] = bytes[i];
                    }
                    else if (bitsInByte > 0)
                    {
                        result[i] = (byte)(bytes[i] & (0xFF << (8 - bitsInByte)));
                    }
                }

                return result;
            }
        }
    }

    /// <summary>Outcome of the optional IP restriction for one request.</summary>
    public sealed class McpIpAccessResult
    {
        /// <summary>Whether the request may proceed to API key validation.</summary>
        public bool Allowed { get; set; }

        /// <summary>
        /// The address the decision was made on: the direct connection address, or — only when that
        /// connection came from a configured trusted proxy — the client named in X-Forwarded-For.
        /// </summary>
        public string ClientIp { get; set; }

        /// <summary>Why the request was refused; null when allowed.</summary>
        public string Reason { get; set; }
    }

    /// <summary>
    /// The optional IP restriction (Admin &gt; Advanced &gt; McpSettings &gt; IP Restrictions), evaluated
    /// before the API key. Off by default: a blank Allowed IP Ranges value admits every address.
    /// <para>
    /// <b>Client address.</b> The direct TCP connection address is used, and X-Forwarded-For is ignored,
    /// unless that direct address is in Trusted Proxies. Only then is the header walked right to left,
    /// skipping hops that are themselves trusted proxies, and the first untrusted address taken as the
    /// client — the same model as ASP.NET Core's forwarded-headers middleware. A caller can prepend
    /// anything it likes to X-Forwarded-For, but cannot forge the entries a trusted proxy appended, which
    /// is why the walk starts from the right and stops at the first untrusted hop.
    /// </para>
    /// <para>
    /// <b>Fails closed.</b> Unlike the throttle and the capability toggles, a configured allowlist that
    /// cannot be applied denies rather than admits: the administrator explicitly asked for a restriction,
    /// and silently allowing everyone is the failure that matters. A non-blank value with no valid
    /// entries denies every request; an unparsable client address is denied.
    /// </para>
    /// </summary>
    public static class McpIpAccess
    {
        /// <summary>Hard cap on X-Forwarded-For entries examined, against a padded header.</summary>
        public const int MaxForwardedHops = 20;

        /// <summary>
        /// Decides whether a request may proceed.
        /// </summary>
        /// <param name="allowedRanges">Allowed IP Ranges setting. Blank means no restriction.</param>
        /// <param name="trustedProxies">Trusted Proxies setting. Blank means X-Forwarded-For is ignored.</param>
        /// <param name="directIp">Direct TCP connection address of the caller.</param>
        /// <param name="forwardedFor">Raw X-Forwarded-For header, or null.</param>
        public static McpIpAccessResult Evaluate(string allowedRanges, string trustedProxies, string directIp, string forwardedFor)
        {
            var allowed = McpIpRangeList.Parse(allowedRanges);
            var trusted = McpIpRangeList.Parse(trustedProxies);
            bool resolved;
            var client = ResolveClientIp(directIp, forwardedFor, trusted, out resolved);
            var clientText = client == null ? (directIp ?? "unknown") : client.ToString();

            if (!allowed.HasTokens)
            {
                return new McpIpAccessResult { Allowed = true, ClientIp = clientText };
            }

            if (allowed.Count == 0)
            {
                return new McpIpAccessResult
                {
                    Allowed = false,
                    ClientIp = clientText,
                    Reason = "Allowed IP Ranges is set but contains no valid address or CIDR range, so every request is refused.",
                };
            }

            if (client == null)
            {
                return new McpIpAccessResult
                {
                    Allowed = false,
                    ClientIp = clientText,
                    Reason = "The caller's address could not be determined.",
                };
            }

            if (!resolved)
            {
                // The walk stopped on a trusted proxy (garbled hop, hop limit, or only proxies listed).
                // Judging the proxy's own address would admit anyone behind it whenever the proxy is also
                // in Allowed IP Ranges.
                return new McpIpAccessResult
                {
                    Allowed = false,
                    ClientIp = clientText,
                    Reason = "The client address could not be resolved from X-Forwarded-For (malformed, too many hops, or only proxies listed).",
                };
            }

            if (allowed.Contains(client))
            {
                return new McpIpAccessResult { Allowed = true, ClientIp = clientText };
            }

            return new McpIpAccessResult
            {
                Allowed = false,
                ClientIp = clientText,
                Reason = "Address " + clientText + " is not in Allowed IP Ranges.",
            };
        }

        /// <summary>
        /// The effective client address: the direct address, unless it is a trusted proxy, in which case
        /// X-Forwarded-For is walked right to left past every trusted hop. Returns null only when the
        /// direct address itself cannot be parsed.
        /// </summary>
        /// <param name="directIp">Direct TCP connection address.</param>
        /// <param name="forwardedFor">Raw X-Forwarded-For header, or null.</param>
        /// <param name="trustedProxies">Parsed Trusted Proxies setting.</param>
        public static IPAddress ResolveClientIp(string directIp, string forwardedFor, McpIpRangeList trustedProxies)
        {
            bool resolved;
            return ResolveClientIp(directIp, forwardedFor, trustedProxies, out resolved);
        }

        /// <summary>
        /// As the three-argument overload, also reporting whether the walk reached an untrusted address.
        /// <paramref name="resolved"/> is false only when the direct peer is a trusted proxy and the walk
        /// stopped on a trusted hop: a garbled entry, the hop limit, or a header naming only proxies. A missing
        /// header is a direct connection and counts as resolved, because a proxy always appends the header and
        /// a caller cannot strip what a trusted proxy added.
        /// </summary>
        /// <param name="directIp">Direct TCP connection address.</param>
        /// <param name="forwardedFor">Raw X-Forwarded-For header, or null.</param>
        /// <param name="trustedProxies">Parsed Trusted Proxies setting.</param>
        /// <param name="resolved">Receives whether the returned address is a real client rather than a proxy.</param>
        public static IPAddress ResolveClientIp(string directIp, string forwardedFor, McpIpRangeList trustedProxies, out bool resolved)
        {
            resolved = true;

            var current = ParseAddress(directIp);

            if (current == null || trustedProxies == null || trustedProxies.Count == 0
                || string.IsNullOrWhiteSpace(forwardedFor) || !trustedProxies.Contains(current))
            {
                return current;
            }

            var hops = forwardedFor.Split(',');
            var examined = 0;

            for (var i = hops.Length - 1; i >= 0; i--)
            {
                if (examined >= MaxForwardedHops)
                {
                    resolved = false;
                    return current;
                }

                var hop = ParseAddress(hops[i]);
                examined++;

                if (hop == null)
                {
                    // A garbled entry: the real client is unknowable, so the caller must not judge the proxy.
                    resolved = false;
                    return current;
                }

                current = hop;

                if (!trustedProxies.Contains(current))
                {
                    return current;
                }
            }

            // Every hop was itself a trusted proxy: no client address was ever named.
            resolved = false;
            return current;
        }

        /// <summary>
        /// Parses one address as it appears in a connection or X-Forwarded-For entry, tolerating a port
        /// (<c>203.0.113.7:51234</c>, <c>[2001:db8::1]:443</c>) and surrounding whitespace or quotes.
        /// Returns null when it is not an address (e.g. <c>unknown</c> or an obfuscated identifier).
        /// </summary>
        /// <param name="value">Raw value.</param>
        public static IPAddress ParseAddress(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var text = value.Trim().Trim('"');

            if (text.StartsWith("[", StringComparison.Ordinal))
            {
                var close = text.IndexOf(']');

                if (close < 0)
                {
                    return null;
                }

                text = text.Substring(1, close - 1);
            }
            else if (text.IndexOf(':') >= 0 && text.IndexOf(':') == text.LastIndexOf(':') && text.IndexOf('.') >= 0)
            {
                // Exactly one colon plus dots: IPv4 with a port.
                text = text.Substring(0, text.IndexOf(':'));
            }

            IPAddress address;

            if (!TryParseStrict(text, out address))
            {
                return null;
            }

            // Drop an IPv6 zone index (fe80::1%12) so it compares by address alone.
            if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            {
                address = new IPAddress(address.GetAddressBytes());
            }

            return Normalize(address);
        }

        /// <summary>
        /// <c>IPAddress.TryParse</c> minus its legacy IPv4 forms. Anything without a colon must be exactly four
        /// decimal octets, 0-255, with no leading zeros, so <c>10</c> (which TryParse reads as 0.0.0.10),
        /// <c>0x0a000001</c> and <c>010.0.0.1</c> (octal, i.e. 8.0.0.1) are rejected rather than silently
        /// meaning a different address. IPv6 (anything with a colon) is left to TryParse.
        /// </summary>
        /// <param name="text">Candidate address, without port or prefix.</param>
        /// <param name="address">Receives the parsed address.</param>
        public static bool TryParseStrict(string text, out IPAddress address)
        {
            address = null;

            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (text.IndexOf(':') < 0)
            {
                var octets = text.Split('.');

                if (octets.Length != 4)
                {
                    return false;
                }

                foreach (var octet in octets)
                {
                    int value;

                    if (octet.Length == 0 || octet.Length > 3 || (octet.Length > 1 && octet[0] == '0')
                        || !int.TryParse(octet, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                        || value > 255)
                    {
                        return false;
                    }
                }
            }

            return IPAddress.TryParse(text, out address);
        }

        /// <summary>Maps an IPv4-mapped IPv6 address back to plain IPv4; anything else is returned as-is.</summary>
        /// <param name="address">Address to normalize.</param>
        public static IPAddress Normalize(IPAddress address)
        {
            if (address != null && address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv4MappedToIPv6)
            {
                return address.MapToIPv4();
            }

            return address;
        }
    }
}
