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

// Called only by the explicit website icon acquisition commands.
internal static class WebsiteIconFetcher
{
    private const int MaxIcon = 256 * 1024, MaxHtml = 64 * 1024;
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
        // Permit global unicast only, excluding documentation and transition ranges.
        return address.AddressFamily == AddressFamily.InterNetworkV6 && (b[0] & 0xe0) == 0x20 &&
            !(b[0] == 0x20 && b[1] == 0x02) &&
            !(b[0] == 0x20 && b[1] == 0x01 && (b[2] == 0 || b[2] == 0x0d && b[3] == 0xb8));
    }

    internal static async Task<ImageSource> GetAsync(string input)
    {
        var fallback = LucideIcons.Globe;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo) || url.HostNameType != UriHostNameType.Dns) return fallback;
        var origin = new UriBuilder(Uri.UriSchemeHttps, url.IdnHost, -1).Uri;
        string key = origin.AbsoluteUri;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        try
        {
            // Do not bypass an OS proxy. Direct connections are pinned to validated DNS answers.
            if (!HttpClient.DefaultProxy.IsBypassed(origin)) return fallback;
            using var handler = new SocketsHttpHandler
            {
                UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
                ConnectCallback = async (context, token) =>
                {
                    var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
                    if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a))) throw new HttpRequestException("Non-public address");
                    foreach (var address in addresses)
                    {
                        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                        try { await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token); return new NetworkStream(socket, true); }
                        catch { socket.Dispose(); if (token.IsCancellationRequested) throw; }
                    }
                    throw new HttpRequestException("Connection failed");
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            async Task<byte[]?> Read(Uri uri, int limit)
            {
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > limit) return null;
                using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                using var buffer = new MemoryStream();
                byte[] block = new byte[4096];
                int count;
                while ((count = await stream.ReadAsync(block, timeout.Token)) > 0)
                {
                    if (buffer.Length + count > limit) return null;
                    buffer.Write(block, 0, count);
                }
                return buffer.ToArray();
            }
            var candidates = new List<Uri>();
            var html = await Read(origin, MaxHtml);
            if (html != null)
            {
                foreach (Match link in Links.Matches(Encoding.UTF8.GetString(html)))
                {
                    var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Match attr in Attributes.Matches(link.Value))
                        attrs[attr.Groups[1].Value] = WebUtility.HtmlDecode(attr.Groups[2].Success ? attr.Groups[2].Value : attr.Groups[3].Success ? attr.Groups[3].Value : attr.Groups[4].Value);
                    if (attrs.TryGetValue("rel", out var rel) && rel.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("icon", StringComparer.OrdinalIgnoreCase) &&
                        attrs.TryGetValue("href", out var href) && Uri.TryCreate(origin, href, out var icon) &&
                        icon.Scheme == "https" && icon.IdnHost == origin.IdnHost && icon.IsDefaultPort && string.IsNullOrEmpty(icon.UserInfo))
                        candidates.Add(new UriBuilder(icon) { Query = "", Fragment = "" }.Uri);
                    if (candidates.Count >= 3) break;
                }
            }
            candidates.Add(new Uri(origin, "/favicon.ico"));
            foreach (var candidate in candidates.Distinct())
            {
                var bytes = await Read(candidate, MaxIcon);
                if (bytes == null || !ValidHeader(bytes)) continue;
                var image = await Task.Run(() =>
                {
                    using var data = new MemoryStream(bytes);
                    var decoder = BitmapDecoder.Create(data, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    if (frame.PixelWidth > 512 || frame.PixelHeight > 512) return null;
                    frame.Freeze();
                    return (ImageSource)frame;
                }, timeout.Token);
                if (image == null) continue;
                if (Cache.Count >= 256) Cache.Clear();
                Cache[key] = image;
                return image;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or FormatException or NotSupportedException or ArgumentException or RegexMatchTimeoutException or System.Runtime.InteropServices.COMException) { }
        return fallback;
    }

    private static bool ValidHeader(byte[] b)
    {
        if (b.Length >= 24 && b.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(16, 4)) is > 0 and <= 512 &&
                BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(20, 4)) is > 0 and <= 512;
        if (b.Length < 22 || b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] != 0) return false;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(4, 2));
        return count is > 0 and <= 16 && b.Length >= 6 + count * 16;
    }
}
