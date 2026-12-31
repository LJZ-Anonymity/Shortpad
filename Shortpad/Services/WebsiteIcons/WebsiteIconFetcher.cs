using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.UI.Media;

namespace Shortpad.Services.WebsiteIcons;

// 仅由显式的网站图标获取命令调用。
internal static class WebsiteIconFetcher
{
    private const int MaxIcon = 512 * 1024, MaxHtml = 64 * 1024;
    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Regex Links = new(@"<link\b[^>]{0,2048}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Attributes = new(@"([\w-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    internal static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        byte[] b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return b[0] != 0 && b[0] != 10 && b[0] != 127 && b[0] < 224 &&
                !(b[0] == 169 && b[1] == 254) && !(b[0] == 172 && b[1] is >= 16 and <= 31) &&
                !(b[0] == 192 && (b[1] == 168 || b[1] == 0 || b[1] == 2)) &&
                !(b[0] == 100 && b[1] is >= 64 and <= 127) &&
                !(b[0] == 198 && b[1] is 18 or 19 or 51) && !(b[0] == 203 && b[1] == 0);
        // 只允许全局单播地址，排除文档与过渡地址段。
        return address.AddressFamily == AddressFamily.InterNetworkV6 && (b[0] & 0xe0) == 0x20 &&
            !(b[0] == 0x20 && b[1] == 0x02) &&
            !(b[0] == 0x20 && b[1] == 0x01 && (b[2] == 0 || b[2] == 0x0d && b[3] == 0xb8));
    }

    internal static bool IsAllowedIconUri(Uri origin, Uri icon) =>
        icon.Scheme == Uri.UriSchemeHttps && icon.IsDefaultPort && string.IsNullOrEmpty(icon.UserInfo) &&
        (icon.IdnHost.Equals(origin.IdnHost, StringComparison.OrdinalIgnoreCase) ||
         icon.IdnHost.Equals("cdn.prod.website-files.com", StringComparison.OrdinalIgnoreCase));

    internal static IReadOnlyList<Uri> IconLinks(Uri origin, string html)
    {
        var result = new List<Uri>();
        foreach (Match link in Links.Matches(html))
        {
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match attr in Attributes.Matches(link.Value))
                attrs[attr.Groups[1].Value] = WebUtility.HtmlDecode(attr.Groups[2].Success ? attr.Groups[2].Value :
                    attr.Groups[3].Success ? attr.Groups[3].Value : attr.Groups[4].Value);
            if (!attrs.TryGetValue("rel", out var rel) ||
                !rel.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(x =>
                    x.Equals("icon", StringComparison.OrdinalIgnoreCase) ||
                    x.Equals("apple-touch-icon", StringComparison.OrdinalIgnoreCase)) ||
                !attrs.TryGetValue("href", out var href) || !Uri.TryCreate(origin, href, out var icon) ||
                !IsAllowedIconUri(origin, icon)) continue;
            result.Add(new UriBuilder(icon) { Query = "", Fragment = "" }.Uri);
            if (result.Count == 6) break;
        }
        return result.Distinct().ToArray();
    }

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
        if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a)))
            throw new HttpRequestException("Non-public address");
        var destination = context.InitialRequestMessage.RequestUri!;
        var proxy = HttpClient.DefaultProxy;
        Uri? proxyUri = proxy.IsBypassed(destination) ? null : proxy.GetProxy(destination);
        if (proxyUri != null && (proxyUri.Scheme != Uri.UriSchemeHttp || !string.IsNullOrEmpty(proxyUri.UserInfo)))
            throw new HttpRequestException("Unsupported system proxy");

        foreach (var address in addresses)
        {
            var socket = proxyUri == null
                ? new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                : new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                if (proxyUri == null)
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token);
                    return new NetworkStream(socket, true);
                }
                await socket.ConnectAsync(proxyUri.Host, proxyUri.Port, token);
                var stream = new NetworkStream(socket, true);
                try
                {
                    // 使用已验证的公网 IP 建立代理隧道，TLS 仍校验原域名。
                    string endpoint = new IPEndPoint(address, context.DnsEndPoint.Port).ToString();
                    byte[] request = Encoding.ASCII.GetBytes($"CONNECT {endpoint} HTTP/1.1\r\nHost: {endpoint}\r\n\r\n");
                    await stream.WriteAsync(request, token);
                    var header = new List<byte>();
                    byte[] one = new byte[1];
                    while (header.Count < 8192)
                    {
                        if (await stream.ReadAsync(one, token) == 0) break;
                        header.Add(one[0]);
                        int n = header.Count;
                        if (n >= 4 && header[n-4] == 13 && header[n-3] == 10 && header[n-2] == 13 && header[n-1] == 10) break;
                    }
                    string response = Encoding.ASCII.GetString(header.ToArray());
                    if (!response.StartsWith("HTTP/1.1 200 ", StringComparison.Ordinal) &&
                        !response.StartsWith("HTTP/1.0 200 ", StringComparison.Ordinal))
                        throw new HttpRequestException("Proxy tunnel rejected");
                    return stream;
                }
                catch { stream.Dispose(); throw; }
            }
            catch (Exception ex) when (ex is SocketException or IOException or HttpRequestException)
            { socket.Dispose(); if (token.IsCancellationRequested) throw; }
        }
        throw new HttpRequestException("Connection failed");

    }

    internal static async Task<ImageSource?> GetAsync(string input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo) || url.HostNameType != UriHostNameType.Dns) return null;
        var origin = new UriBuilder(Uri.UriSchemeHttps, url.IdnHost, -1).Uri;
        string key = origin.AbsoluteUri;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var handler = new SocketsHttpHandler
            {
                UseProxy = false, UseCookies = false, AllowAutoRedirect = false, ConnectCallback = ConnectAsync
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            async Task<byte[]?> Read(Uri uri, int limit, bool prefix = false)
            {
                for (int redirects = 0; redirects <= 3; redirects++)
                {
                    if (!IsAllowedIconUri(origin, uri)) return null;
                    using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                    {
                        if (!Uri.TryCreate(uri, location, out var next)) return null;
                        uri = next;
                        continue;
                    }
                    if (!response.IsSuccessStatusCode || (!prefix && response.Content.Headers.ContentLength > limit)) return null;
                    using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                    using var buffer = new MemoryStream();
                    byte[] block = new byte[4096];
                    while (buffer.Length < limit)
                    {
                        int count = await stream.ReadAsync(block.AsMemory(0, Math.Min(block.Length, limit - (int)buffer.Length)), timeout.Token);
                        if (count == 0) return buffer.ToArray();
                        buffer.Write(block, 0, count);
                    }
                    if (prefix) return buffer.ToArray();
                    return await stream.ReadAsync(block.AsMemory(0, 1), timeout.Token) == 0 ? buffer.ToArray() : null;
                }
                return null;
            }
            var candidates = new List<Uri>();
            byte[]? html = null;
            try { html = await Read(origin, MaxHtml, prefix: true); }
            catch (HttpRequestException) { }
            if (html != null) candidates.AddRange(IconLinks(origin, Encoding.UTF8.GetString(html)));
            candidates.Add(new Uri(origin, "/favicon.ico"));
            foreach (var candidate in candidates.Distinct())
            {
                byte[]? bytes;
                try { bytes = await Read(candidate, MaxIcon); }
                catch (HttpRequestException) { continue; }
                if (bytes == null || !ValidHeader(bytes)) continue;
                ImageSource? image;
                try
                {
                    image = await Task.Run(() =>
                    {
                        using var data = new MemoryStream(bytes);
                        var decoder = BitmapDecoder.Create(data, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        var frame = decoder.Frames[0];
                        if (frame.PixelWidth > 512 || frame.PixelHeight > 512) return null;
                        frame.Freeze();
                        return (ImageSource)frame;
                    }, timeout.Token);
                }
                catch (Exception ex) when (ex is IOException or NotSupportedException or System.Runtime.InteropServices.COMException) { continue; }
                if (image == null) continue;
                if (Cache.Count >= 256) Cache.Clear();
                Cache[key] = image;
                return image;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or
            SocketException or FormatException or NotSupportedException or ArgumentException or RegexMatchTimeoutException or
            System.Runtime.InteropServices.COMException) { }
        return null;
    }

    internal static bool ValidHeader(byte[] b)
    {
        if (b.Length >= 24 && b.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(16, 4)) is > 0 and <= 512 &&
                BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(20, 4)) is > 0 and <= 512;
        if (b.Length < 22 || b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] != 0) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(4, 2));
        return count is > 0 and <= 16 && b.Length >= 6 + count * 16;
    }
}
