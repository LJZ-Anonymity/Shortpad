using System.Collections.Generic;
using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Shortpad.Helpers.Common
{
    /// <summary>
    /// 域名 / URL 解析相关公共工具：TLD 后缀表、根域名提取。
    /// </summary>
    public static class DomainHelper
    {
        private static readonly char[] AuthorityTailSeparators = { '/', '?', '#' };

        private static readonly Regex SchemePattern = new(
            @"^(?<scheme>[A-Za-z][A-Za-z0-9+.-]*):",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex WhitespacePattern = new(
            @"\s+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// 常见顶级域名（不含前导点，忽略大小写）。
        /// </summary>
        private static readonly HashSet<string> KnownTlds = new(StringComparer.OrdinalIgnoreCase)
        {
            "com", "cn", "net", "org", "gov", "edu", "io", "co", "me", "info", "biz",
            "tv", "cc", "us", "uk", "jp", "kr", "de", "fr", "ru", "in", "au", "ca",
            "br", "it", "es", "nl", "se", "no", "fi", "dk", "pl", "ch", "at", "be",
            "pt", "gr", "cz", "hu", "ro", "sk", "bg", "hr", "si", "ee", "lv", "lt",
            "lu", "mt", "cy", "hk", "tw", "mo", "sg", "my", "id", "th", "vn", "ph",
            "nz", "za", "mx", "ar", "app", "dev", "ai", "cloud", "xyz", "top",
            "site", "online", "tech", "store", "shop", "vip", "club", "fun",
            "live", "pro", "asia"
        };

        /// <summary>
        /// 常见二级公共后缀（如 com.cn、co.uk），忽略大小写。
        /// </summary>
        private static readonly HashSet<string> KnownSecondLevelSuffixes = new(StringComparer.OrdinalIgnoreCase)
        {
            "com.cn", "net.cn", "org.cn", "gov.cn", "edu.cn", "ac.cn",
            "com.hk", "com.tw", "com.mo", "com.sg", "com.my",
            "com.au", "net.au", "org.au",
            "com.br", "com.mx", "com.ar",
            "co.uk", "org.uk", "ac.uk", "gov.uk",
            "co.jp", "ne.jp", "or.jp",
            "co.kr", "or.kr",
            "co.nz", "co.in", "co.za", "co.id", "co.th", "co.il",
            "com.vn", "com.ph"
        };

        /// <summary>
        /// 检查主机名是否以已知的顶级域名后缀结尾（含二级后缀）。
        /// </summary>
        public static bool EndsWithKnownTld(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;

            // 先匹配更具体的二级后缀（com.cn / co.uk 等）
            foreach (var suffix in KnownSecondLevelSuffixes)
            {
                if (host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            // 再匹配最后一段是否为已知一级后缀
            int lastDot = host.LastIndexOf('.');
            if (lastDot < 0 || lastDot == host.Length - 1) return false;
            return KnownTlds.Contains(host[(lastDot + 1)..]);
        }

        /// <summary>
        /// 从 URL 中提取网站根域名名称（自动剥离协议、子域名和公共后缀）。
        /// 例：https://cn.example.com -> example
        /// </summary>
        public static string GetWebsiteNameFromUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return url;

            Uri uri;
            try
            {
                string trimmed = url.Trim();
                if (!trimmed.Contains("://", StringComparison.Ordinal))
                    trimmed = "https://" + trimmed.TrimStart('/');
                uri = new Uri(trimmed);
            }
            catch
            {
                return url;
            }

            if (uri.HostNameType == UriHostNameType.IPv4 || uri.HostNameType == UriHostNameType.IPv6)
                return uri.Host;

            string host = uri.Host;
            if (string.IsNullOrWhiteSpace(host)) return url;

            string[] parts = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length <= 1) return host;

            int suffixLength = 1;
            if (parts.Length >= 2 && KnownSecondLevelSuffixes.Contains(parts[^2] + "." + parts[^1]))
                suffixLength = 2;

            int bodyCount = parts.Length - suffixLength;
            if (bodyCount <= 0) return host;

            return parts[bodyCount - 1];
        }

        /// <summary>
        /// 将用户在“打开网址”输入框中键入的内容规范化为可直接交给默认浏览器打开的地址。
        /// 保留已有协议（http/https 仅规范协议大小写，其它自定义协议原样返回）、
        /// 协议相对地址、路径、查询串、片段、端口、IPv4/IPv6 与 localhost；
        /// 仅当省略协议且主机名为单个标识符时补全 https:// 与 .com。
        /// </summary>
        public static string NormalizeUrlFromInput(string? input)
        {
            string text = (input ?? string.Empty).Trim();
            if (text.Length == 0)
                return string.Empty;

            Match schemeMatch = SchemePattern.Match(text);
            if (schemeMatch.Success)
            {
                string schemeName = schemeMatch.Groups["scheme"].Value;
                // 形如 example.com:8080、localhost:3000 的输入是“主机:端口”，不是自定义协议。
                // 带点的 scheme 也只在显式写了 :// 时才按协议处理。
                bool looksLikeProtocol = text.AsSpan(schemeMatch.Length).StartsWith("//")
                    || (!schemeName.Contains('.') && !schemeName.Equals("localhost", StringComparison.OrdinalIgnoreCase));

                if (looksLikeProtocol)
                {
                    if (schemeName.Equals("http", StringComparison.OrdinalIgnoreCase)
                        || schemeName.Equals("https", StringComparison.OrdinalIgnoreCase))
                    {
                        string rest = text.Substring(schemeMatch.Length);
                        rest = rest.StartsWith("//", StringComparison.Ordinal)
                            ? rest.Substring(2)
                            : rest.TrimStart('/');

                        int split = rest.IndexOfAny(AuthorityTailSeparators);
                        string rawAuthority = split >= 0 ? rest.Substring(0, split) : rest;
                        string tail = split >= 0 ? rest.Substring(split) : string.Empty;
                        string authority = WhitespacePattern.Replace(rawAuthority, string.Empty);
                        if (!IsValidAuthority(authority))
                            return string.Empty;

                        return schemeName.ToLowerInvariant() + "://" + authority + tail;
                    }

                    // mailto:、ftp://、file://、ms-settings: 等其它协议保持原样，交给系统处理。
                    return text;
                }
            }

            // 协议相对地址 //example.com/path
            if (text.StartsWith("//", StringComparison.Ordinal))
                text = text.Substring(2);
            else if (text.StartsWith("/", StringComparison.Ordinal))
                text = text.TrimStart('/');

            int authorityEnd = text.IndexOfAny(AuthorityTailSeparators);
            string rawHostPart = authorityEnd >= 0 ? text.Substring(0, authorityEnd) : text;
            string remaining = authorityEnd >= 0 ? text.Substring(authorityEnd) : string.Empty;
            string hostPart = WhitespacePattern.Replace(rawHostPart, string.Empty);
            if (hostPart.Length == 0)
                return string.Empty;

            // 未加方括号的裸 IPv6 地址（如 ::1、2001:db8::1）
            if (!hostPart.StartsWith("[", StringComparison.Ordinal)
                && hostPart.IndexOf(':') != hostPart.LastIndexOf(':')
                && IPAddress.TryParse(hostPart, out IPAddress? bareIpv6)
                && bareIpv6.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return "https://[" + hostPart + "]" + remaining;
            }

            string userInfo = string.Empty;
            int atIndex = hostPart.LastIndexOf('@');
            if (atIndex >= 0)
            {
                userInfo = hostPart.Substring(0, atIndex + 1);
                hostPart = hostPart.Substring(atIndex + 1);
            }
            if (hostPart.Length == 0)
                return string.Empty;

            bool bracketedIpv6 = false;
            string host;
            string port = string.Empty;
            if (hostPart.StartsWith("[", StringComparison.Ordinal))
            {
                int closeBracket = hostPart.IndexOf(']');
                if (closeBracket < 0)
                    return string.Empty;

                host = hostPart.Substring(1, closeBracket - 1);
                string afterBracket = hostPart.Substring(closeBracket + 1);
                if (afterBracket.Length > 0)
                {
                    if (!IsValidPort(afterBracket))
                        return string.Empty;
                    port = afterBracket;
                }

                if (!IPAddress.TryParse(host, out IPAddress? ipv6)
                    || ipv6.AddressFamily != AddressFamily.InterNetworkV6)
                    return string.Empty;
                bracketedIpv6 = true;
            }
            else
            {
                int colon = hostPart.IndexOf(':');
                if (colon >= 0)
                {
                    // 未加方括号时，冒号只能是单个端口分隔符
                    if (hostPart.LastIndexOf(':') != colon)
                        return string.Empty;

                    string portPart = hostPart.Substring(colon);
                    if (!IsValidPort(portPart))
                        return string.Empty;
                    port = portPart;
                    host = hostPart.Substring(0, colon);
                }
                else
                {
                    host = hostPart;
                }
            }

            host = host.Trim('.');
            if (host.Length == 0)
                return string.Empty;

            if (!bracketedIpv6)
            {
                if (host.IndexOf('\\') >= 0
                    || Uri.CheckHostName(host) == UriHostNameType.Unknown)
                    return string.Empty;
            }

            UriHostNameType hostType = Uri.CheckHostName(host);
            bool isIp = hostType is UriHostNameType.IPv4 or UriHostNameType.IPv6;
            bool isLocalhost = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
            bool appendDefaultTld = !isIp && !isLocalhost && !host.Contains('.');
            string normalizedHost = appendDefaultTld ? host + ".com" : host;
            string authorityOut = userInfo
                + (bracketedIpv6 ? "[" + normalizedHost + "]" : normalizedHost)
                + port;

            if (!IsValidAuthority(authorityOut))
                return string.Empty;

            return "https://" + authorityOut + remaining;
        }

        private static bool IsValidPort(string portWithColon)
        {
            if (portWithColon.Length <= 1 || portWithColon[0] != ':')
                return false;
            if (!int.TryParse(portWithColon.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture,
                    out int port))
                return false;
            return port is >= 0 and <= 65535;
        }

        private static bool IsValidAuthority(string authority)
        {
            if (string.IsNullOrWhiteSpace(authority)
                || authority.IndexOf('\\') >= 0
                || authority.EndsWith(":", StringComparison.Ordinal))
                return false;

            return Uri.TryCreate("https://" + authority, UriKind.Absolute, out Uri? uri)
                && !string.IsNullOrWhiteSpace(uri.Host);
        }
    }
}
