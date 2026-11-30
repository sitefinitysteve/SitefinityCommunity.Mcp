// ============================================================================
// SitefinityCommunity.Mcp - Sitefinity Plugin
// Drop this file into your Sitefinity web app project.
//
// Mirror of SitefinityCommunity.Mcp.Security.SecretRedactor (MCP server side)
// targeting .NET Framework 4.8 (non-source-generated Regex).
// ============================================================================

#if NET
// Only the MCP test project (nullable enabled) defines NET; .NET Framework builds skip this block.
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    /// <summary>
    /// Scrubs credentials, tokens, and connection-string secrets out of strings and dictionaries
    /// before they leave the Sitefinity process. Defense-in-depth against widget/form values
    /// or log content that the LLM should never see in raw form.
    /// </summary>
    public static class McpSecretRedactor
    {
        public const string Placeholder = "[REDACTED]";

        private static readonly HashSet<string> ExactDenyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "password", "pwd", "secret", "apikey", "api_key", "apitoken", "api_token",
            "token", "accesstoken", "access_token", "refreshtoken", "refresh_token",
            "clientsecret", "client_secret", "connectionstring", "connection_string",
            "privatekey", "private_key", "smtppassword", "bearer", "authorization",
            "cookie", "x-api-key", "x_api_key", "appkey", "app_key",
        };

        private static readonly string[] SubstringDenyFragments =
            { "password", "secret", "apikey", "clientsecret", "privatekey" };

        private static readonly Regex JwtPattern =
            new Regex(@"eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}", RegexOptions.Compiled);

        private static readonly Regex BearerPattern =
            new Regex(@"\b(Authorization|Bearer|Basic)\s+[A-Za-z0-9+/=._\-]{20,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AwsAccessKeyPattern =
            new Regex(@"\b(?:AKIA|ASIA)[0-9A-Z]{16}\b", RegexOptions.Compiled);

        private static readonly Regex AwsSecretPattern =
            new Regex(@"\b(aws_secret_access_key|awssecretkey)\s*=\s*[A-Za-z0-9/+=]{40}\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InstrumentationKeyPattern =
            new Regex(@"InstrumentationKey\s*=\s*[A-Fa-f0-9\-]{36}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OpenAIKeyPattern =
            new Regex(@"\bsk-[A-Za-z0-9_\-]{20,}\b", RegexOptions.Compiled);

        private static readonly Regex SlackTokenPattern =
            new Regex(@"\bxox[baprs]-[A-Za-z0-9\-]{10,}\b", RegexOptions.Compiled);

        private static readonly Regex GitHubTokenPattern =
            new Regex(@"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}\b|\bgithub_pat_[A-Za-z0-9_]{30,}\b", RegexOptions.Compiled);

        private static readonly Regex AzureStorageKeyPattern =
            new Regex(@"AccountKey\s*=\s*[A-Za-z0-9+/=]{20,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ConnStringPasswordPattern =
            new Regex(@"\b(Password|Pwd)\s*=\s*([^;""'\s]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex QuotedPasswordPattern =
            new Regex(@"\b(Password|Pwd)\s*=\s*(""[^""]*""|'[^']*')", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BasicAuthPattern =
            new Regex(@"\bBasic\s+(?=[A-Za-z0-9+/]*[0-9=])[A-Za-z0-9+/]{8,}={0,2}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ApiKeyHeaderPattern =
            new Regex(@"\b(X-MCP-API-Key|X-Api-Key|Api-Key|Ocp-Apim-Subscription-Key)\s*[:=]\s*[^\s;,&""']{6,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SharedAccessKeyPattern =
            new Regex(@"\b(SharedAccessKey|SharedAccessSignature)\s*=\s*[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UrlSecretParamPattern =
            new Regex(@"([?&;](?:api[_\-]?key|access_token|refresh_token|id_token|token|sig|client_secret|password|pwd|key|code))=([^&#\s""'<>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex JsonSecretPropertyPattern =
            new Regex(@"""([A-Za-z0-9_\-]*(?:password|passwd|pwd|secret|apikey|api_key|api-key|token|privatekey|private_key)[A-Za-z0-9_\-]*)""\s*:\s*""(?:[^""\\]|\\.)*""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PemPrivateKeyPattern =
            new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|$)", RegexOptions.Compiled);

        public static bool IsDeniedKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            if (ExactDenyKeys.Contains(key))
            {
                return true;
            }

            foreach (var fragment in SubstringDenyFragments)
            {
                if (key.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static string Redact(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input ?? string.Empty;
            }

            var s = input;
            s = PemPrivateKeyPattern.Replace(s, "[REDACTED:private-key]");
            s = JwtPattern.Replace(s, "[REDACTED:jwt]");
            s = BearerPattern.Replace(s, m => m.Groups[1].Value + " [REDACTED:bearer]");
            s = BasicAuthPattern.Replace(s, "Basic [REDACTED:basic]");
            s = ApiKeyHeaderPattern.Replace(s, m => m.Groups[1].Value + ": [REDACTED:api-key]");
            s = AwsAccessKeyPattern.Replace(s, "[REDACTED:aws-key]");
            s = AwsSecretPattern.Replace(s, m => m.Groups[1].Value + "=[REDACTED:aws-secret]");
            s = InstrumentationKeyPattern.Replace(s, "InstrumentationKey=[REDACTED:appinsights]");
            s = OpenAIKeyPattern.Replace(s, "[REDACTED:openai]");
            s = SlackTokenPattern.Replace(s, "[REDACTED:slack]");
            s = GitHubTokenPattern.Replace(s, "[REDACTED:github]");
            s = AzureStorageKeyPattern.Replace(s, "AccountKey=[REDACTED:azure-storage]");
            s = SharedAccessKeyPattern.Replace(s, m => m.Groups[1].Value + "=[REDACTED:sas]");
            s = UrlSecretParamPattern.Replace(s, m => m.Groups[1].Value + "=[REDACTED]");
            s = JsonSecretPropertyPattern.Replace(s, m => "\"" + m.Groups[1].Value + "\":\"[REDACTED]\"");
            s = QuotedPasswordPattern.Replace(s, m => m.Groups[1].Value + "=[REDACTED]");
            s = ConnStringPasswordPattern.Replace(s, m => m.Groups[1].Value + "=[REDACTED]");
            return s;
        }

        public static Dictionary<string, string> RedactDictionary(IDictionary<string, string> properties)
        {
            var result = new Dictionary<string, string>(properties.Count);
            foreach (var kvp in properties)
            {
                result[kvp.Key] = IsDeniedKey(kvp.Key) ? Placeholder : Redact(kvp.Value);
            }
            return result;
        }
    }
}
