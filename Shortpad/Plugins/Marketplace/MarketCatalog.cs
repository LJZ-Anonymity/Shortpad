using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shortpad.Contracts.Constants;

namespace Shortpad.Plugins.Marketplace;

internal sealed record MarketIndex(int SchemaVersion, MarketPlugin[] Plugins, MarketRevocation[]? Revocations);
internal sealed record MarketRevocation(string Id, string Version, string Sha256, string Reason);
internal sealed record MarketPlugin(string Id, string Name, string Author, string Description,
    string License, string Repository, MarketVersion[] Versions);
internal sealed record MarketVersion(string Version, int MinHostApi, string[] Platforms,
    string Url, string Sha256, long Size);
internal sealed record MarketEntry(MarketPlugin Plugin, MarketVersion Release)
{
    public string Label => $"{Plugin.Name}  {Release.Version} · {Plugin.Author}";
}

/// <summary>
/// 加载并校验插件市场索引，限制索引和安装包大小以及允许的下载地址。
/// 只输出当前宿主 API 支持、当前平台可用且未被撤销的版本。
/// </summary>
internal static partial class MarketCatalog
{
    internal const long MaxPackageBytes = 64 * 1024 * 1024;
    private const int MaxIndexBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(60) };

    [GeneratedRegex(@"^[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*$")]
    private static partial Regex IdPattern();
    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9-]+)/([A-Za-z0-9_.-]+)$")]
    private static partial Regex RepoPattern();
    [GeneratedRegex(@"^[0-9a-f]{64}$")]
    private static partial Regex HashPattern();
    [GeneratedRegex(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$")]
    private static partial Regex VersionPattern();
    [GeneratedRegex(@"^[A-Za-z0-9_.-]+\.dll$", RegexOptions.IgnoreCase)]
    private static partial Regex DllPattern();
    [GeneratedRegex(@"^/repos/[A-Za-z0-9-]+/[A-Za-z0-9_.-]+/contents/index\.json$")]
    private static partial Regex ContentsPattern();

    private static bool IsIndexUri(Uri uri) =>
        uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        ((uri.Host == "raw.githubusercontent.com" && uri.Query.Length == 0) ||
         (uri.Host == "api.github.com" && ContentsPattern().IsMatch(uri.AbsolutePath) &&
          (uri.Query.Length == 0 || Regex.IsMatch(uri.Query, @"^\?ref=[A-Za-z0-9_.-]+$"))));

    internal static async Task<MarketEntry[]> LoadAsync(string source, CancellationToken token)
    {
        // 索引既可以来自本地文件，也可以是受限的 GitHub raw/Contents API 地址。
        byte[] bytes;
        if (File.Exists(source))
        {
            using var file = File.OpenRead(source);
            bytes = await ReadBoundedAsync(file, MaxIndexBytes, token);
        }
        else
        {
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || !IsIndexUri(uri))
                throw new InvalidDataException("索引地址须为 GitHub raw、Contents API 地址或本地文件。");
            bytes = await DownloadAsync(uri, MaxIndexBytes, false, token);
        }
        var index = JsonSerializer.Deserialize<MarketIndex>(bytes, Json);
        if (index?.SchemaVersion != 1 || index.Plugins is null)
            throw new InvalidDataException("不支持的市场索引格式。");
        var revocations = index.Revocations ?? [];
        if (revocations.Any(r => r is null || string.IsNullOrEmpty(r.Id) || !IdPattern().IsMatch(r.Id) ||
            string.IsNullOrEmpty(r.Version) || !VersionPattern().IsMatch(r.Version) ||
            string.IsNullOrEmpty(r.Sha256) || !HashPattern().IsMatch(r.Sha256) ||
            string.IsNullOrWhiteSpace(r.Reason)))
            throw new InvalidDataException("市场撤销记录无效。");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<MarketEntry>();
        foreach (var plugin in index.Plugins)
        {
            // 逐项校验字段、ID 唯一性和仓库地址，任意一项无效都拒绝整个索引。
            if (plugin is null || string.IsNullOrEmpty(plugin.Id) || plugin.Id.Length > 128 ||
                !IdPattern().IsMatch(plugin.Id) || !ids.Add(plugin.Id) ||
                string.IsNullOrWhiteSpace(plugin.Name) || string.IsNullOrWhiteSpace(plugin.Author) ||
                plugin.Description is null || plugin.Versions is null || plugin.Versions.Length == 0)
                throw new InvalidDataException("插件信息无效或 ID 重复。");
            var repo = RepoPattern().Match(plugin.Repository ?? "");
            if (!repo.Success || repo.Groups[2].Value is "." or "..")
                throw new InvalidDataException("插件仓库地址无效。");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var release in plugin.Versions)
            {
                if (release is null || string.IsNullOrEmpty(release.Version) || release.Version.Length > 64 ||
                    !VersionPattern().IsMatch(release.Version) ||
                    !Version.TryParse(release.Version.Split('-')[0], out _) || !seen.Add(release.Version) ||
                    release.MinHostApi < 1 || release.Platforms is null || release.Platforms.Length == 0 ||
                    release.Platforms.Distinct(StringComparer.Ordinal).Count() != release.Platforms.Length ||
                    release.Platforms.Any(p => p is not ("portable" or "windows" or "linux" or "macos")) ||
                    (release.Platforms.Contains("portable") && release.Platforms.Length != 1) ||
                    string.IsNullOrEmpty(release.Sha256) || !HashPattern().IsMatch(release.Sha256) ||
                    release.Size <= 0 || release.Size > MaxPackageBytes ||
                    !Uri.TryCreate(release.Url, UriKind.Absolute, out var asset) ||
                    !IsReleaseAsset(asset, repo.Groups[1].Value, repo.Groups[2].Value))
                    throw new InvalidDataException("插件版本信息无效。");
                bool revoked = revocations.Any(r => r.Sha256 == release.Sha256 ||
                    (string.Equals(r.Id, plugin.Id, StringComparison.OrdinalIgnoreCase) && r.Version == release.Version));
                // 被撤销、宿主 API 过低或平台不匹配的版本不进入可安装列表。
                if (!revoked && release.MinHostApi <= HostProtocol.Version &&
                    (release.Platforms.Contains("portable") || release.Platforms.Contains("windows")))
                    entries.Add(new(plugin, release));
            }
        }
        return entries.OrderBy(e => e.Plugin.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(e => e.Release.Version, Comparer<string>.Create((a, b) => MarketVersionStatus.Compare(a, b) ?? 0))
            .ToArray();
    }

    internal static Version ParseVersion(string value) =>
        Version.TryParse(value.Split('-')[0], out var parsed) ? parsed : new Version(0, 0);

    private static bool IsReleaseAsset(Uri uri, string owner, string repo)
    {
        var parts = uri.AbsolutePath.Split('/');
        return uri.Scheme == "https" && uri.Host == "github.com" && uri.IsDefaultPort &&
            uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
            parts.Length == 7 && parts[1] == owner && parts[2] == repo &&
            parts[3] == "releases" && parts[4] == "download" &&
            Regex.IsMatch(parts[5], @"^[A-Za-z0-9_.-]+$") && !parts[5].Contains("..") &&
            DllPattern().IsMatch(parts[6]) && !parts[6].Contains("..");
    }

    internal static Task<byte[]> DownloadPackageAsync(MarketVersion release, CancellationToken token) =>
        DownloadAsync(new Uri(release.Url), checked((int)release.Size), true, token);

    private static async Task<byte[]> DownloadAsync(Uri uri, int limit, bool asset, CancellationToken token)
    {
        // 最多跟随 5 次重定向；重定向目标必须仍是允许的 GitHub 下载主机。
        for (int i = 0; i < 5; i++)
        {
            bool allowed = uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                (asset ? uri.Host is "github.com" or "release-assets.githubusercontent.com" or
                    "objects.githubusercontent.com" or "github-releases.githubusercontent.com"
                    : IsIndexUri(uri));
            if (!allowed) throw new InvalidDataException("下载地址不受支持。");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("Shortpad-Market/1.0");
            if (!asset && uri.Host == "api.github.com")
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.raw+json"));
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (!asset || response.Headers.Location is not { } location)
                    throw new InvalidDataException("索引地址不允许重定向。");
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("下载文件过大。");
            using var stream = await response.Content.ReadAsStreamAsync(token);
            return await ReadBoundedAsync(stream, limit, token);
        }
        throw new InvalidDataException("下载重定向次数过多。");
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, int limit, CancellationToken token)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), token)) != 0)
        {
            if (output.Length + count > limit) throw new InvalidDataException("文件超出大小限制。");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }
}
