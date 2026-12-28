using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Shortpad.Helpers.Common;
using Shortpad.Helpers.Platform;

namespace Shortpad.Services.Updates;

internal sealed record ReleaseInfo(string Version, DateTimeOffset? Published, string Notes, Uri Page);
internal sealed record UpdateCheckResult(ReleaseInfo? Release, bool Newer, string Message, bool Success);

/// <summary>
/// 检查 GitHub 最新正式版本并保存自动检查偏好。
/// 同一时间只允许一个网络检查，结果会缓存在 <see cref="Result"/> 中。
/// </summary>
internal sealed class UpdateService : INotifyPropertyChanged
{
    internal static UpdateService Current { get; } = new();
    private static readonly HttpClient Client = CreateClient();
    // 串行化手动检查与自动检查，避免并发请求和 Result 覆盖。
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool loadedPreferences;
    private bool automatic = true;
    private UpdateCheckResult? result;
    private DateTimeOffset lastCheck;

    public event PropertyChangedEventHandler? PropertyChanged;
    public UpdateCheckResult? Result
    {
        get => result;
        private set
        {
            result = value;
            PropertyChanged?.Invoke(this, new(nameof(Result)));
            PropertyChanged?.Invoke(this, new(nameof(HasUpdate)));
        }
    }
    public bool HasUpdate => Result?.Newer == true;
    internal bool Automatic
    {
        get
        {
            if (!loadedPreferences)
            {
                // 偏好文件只需读取一次；损坏或不可读时保持默认开启，不影响更新检查。
                loadedPreferences = true;
                try
                {
                    if (File.Exists(PreferencesPath))
                        automatic = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PreferencesPath))?.Automatic ?? true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            }
            return automatic;
        }
    }

    private static string PreferencesPath => Path.Combine(AppPathHelper.AppDataRoot, "update-preferences.json");
    private sealed record Preferences(bool Automatic);

    internal bool SetAutomatic(bool enabled)
    {
        try
        {
            // 先写临时文件再原子替换，避免中途退出把偏好文件写坏。
            string path = PreferencesPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(new Preferences(enabled)));
                File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            automatic = enabled;
            loadedPreferences = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal async Task<UpdateCheckResult> CheckAsync(bool automaticCheck = false)
    {
        await gate.WaitAsync();
        try
        {
            // 自动检查在刚检查过且已有结果时直接返回缓存；手动检查不受此限制。
            if (automaticCheck && (!Automatic || DateTimeOffset.UtcNow - lastCheck < TimeSpan.FromHours(1)) && Result != null)
                return Result;
            if (automaticCheck && !Automatic)
                return new(null, false, "自动检查已关闭", false);
            lastCheck = DateTimeOffset.UtcNow;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await Client.GetAsync(
                "https://api.github.com/repos/LJZ-Anonymity/Shortpad/releases/latest", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return Result = new(null, false, "尚无可用的正式发布版本", false);
            if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429)
                return Result = new(null, false, "GitHub 请求受限，请稍后重试", false);
            response.EnsureSuccessStatusCode();
            // 发布说明可能较大，限制声明长度和实际读取字节数，防止异常响应耗尽内存。
            if (response.Content.Headers.ContentLength > 262144) throw new InvalidDataException();
            using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[8192];
            int read;
            while ((read = await input.ReadAsync(chunk, timeout.Token)) != 0)
            {
                if (buffer.Length + read > 262144) throw new InvalidDataException();
                buffer.Write(chunk, 0, read);
            }
            var release = ParseRelease(buffer.ToArray());
            if (release == null || !TryVersion(release.Version, out var remote) ||
                !TryVersion(VersionHelper.CurrentVersion, out var local))
                return Result = new(null, false, "发布版本信息格式无效", false);
            bool newer = remote > local;
            return Result = new(release, newer, newer ? "发现新版本 " + release.Version : "当前已是最新版本", true);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            return Result = new(null, false, "检查更新失败，请检查网络后重试", false);
        }
        finally { gate.Release(); }
    }

    internal static bool TryVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        if (!Version.TryParse(text, out var parsed)) return false;
        version = new(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
        return true;
    }

    internal static ReleaseInfo? ParseRelease(byte[] json)
    {
        // 只接受带合法版本标签的正式版本，草稿和预发布版本一律忽略。
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String ||
            !TryVersion(tag.GetString(), out _)) return null;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True ||
            root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;
        string name = tag.GetString()!;
        DateTimeOffset? date = root.TryGetProperty("published_at", out var published) &&
            published.ValueKind == JsonValueKind.String && published.TryGetDateTimeOffset(out var value) ? value : null;
        string notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString()! : "";
        return new(name.TrimStart('v', 'V'), date, notes,
            new Uri("https://github.com/LJZ-Anonymity/Shortpad/releases/tag/" + Uri.EscapeDataString(name)));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Shortpad-UpdateChecker");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
