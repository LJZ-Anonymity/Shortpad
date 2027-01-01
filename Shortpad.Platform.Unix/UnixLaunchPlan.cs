using System.Diagnostics;
using Shortpad.Contracts.Launching;

namespace Shortpad.Platform.Unix;

internal static class UnixLaunchPlan
{
    internal static ProcessStartInfo Create(LaunchRequest request, UnixDesktop desktop,
        Func<string, bool> executable, Func<string, bool> fileExists, Func<string, bool> directoryExists,
        Func<string, string?> findOnPath)
    {
        if (string.IsNullOrWhiteSpace(request.Location) || request.Location.Contains('\0'))
            throw new ArgumentException("启动目标为空或无效。");
        if (request.RunAsAdmin)
            throw new NotSupportedException("当前平台尚未支持管理员启动。");
        if (request.Kind == LaunchKind.OpenFile && request.WindowStyle != WindowShowStyle.Normal)
            throw new NotSupportedException("当前平台不支持指定窗口状态。");

        if (request.Kind == LaunchKind.OpenDesktopEntry)
        {
            if (desktop != UnixDesktop.Linux || !Path.IsPathFullyQualified(request.Location) ||
                !request.Location.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) || !fileExists(request.Location))
                throw new NotSupportedException("当前平台或路径不支持桌面项启动。");
            if (!string.IsNullOrWhiteSpace(request.Arguments) || !string.IsNullOrWhiteSpace(request.WorkingDirectory) ||
                request.WindowStyle != WindowShowStyle.Normal || request.TryActivateExistingWindow)
                throw new NotSupportedException("桌面项启动不支持额外参数、工作目录或窗口选项。");
            string gio = findOnPath("gio") ?? throw new NotSupportedException("未找到 gio，无法启动桌面项。");
            var launch = StartInfo(gio);
            launch.ArgumentList.Add("launch");
            launch.ArgumentList.Add(request.Location);
            return launch;
        }

        if (request.Kind is LaunchKind.OpenWebsite or LaunchKind.OpenUri)
        {
            if (!Uri.TryCreate(request.Location, UriKind.Absolute, out _))
                throw new ArgumentException("请输入有效的绝对地址。");
            if (request.Kind == LaunchKind.OpenWebsite && request.WebsiteMode != 0)
            {
                if (request.WebsiteMode != 8 || string.IsNullOrWhiteSpace(request.BrowserPath) || !executable(request.BrowserPath))
                    throw new NotSupportedException("当前平台不支持此浏览器配置。");
                var browser = StartInfo(request.BrowserPath);
                browser.ArgumentList.Add(request.Location);
                return browser;
            }
            return OpenWithSystem(request.Location, desktop, findOnPath);
        }

        if (request.Kind != LaunchKind.OpenFile)
            throw new NotSupportedException("当前平台不支持此启动类型。");

        string path = request.Location;
        string? arguments = request.Arguments;
        if (!request.LiteralLocation && !fileExists(path) && !directoryExists(path))
        {
            var split = SplitFirstArgument(path);
            path = split.File;
            arguments ??= split.Arguments;
        }
        string? resolved = path.StartsWith('/') ? path : fileExists(path) ? Path.GetFullPath(path) : findOnPath(path);
        if (resolved != null && executable(resolved))
        {
            var info = StartInfo(resolved);
            info.Arguments = arguments ?? "";
            if (!string.IsNullOrWhiteSpace(request.WorkingDirectory)) info.WorkingDirectory = request.WorkingDirectory;
            return info;
        }
        if (!fileExists(path) && !directoryExists(path)) throw new FileNotFoundException("找不到启动目标。", path);
        if (!string.IsNullOrWhiteSpace(arguments) || !string.IsNullOrWhiteSpace(request.WorkingDirectory))
            throw new NotSupportedException("系统关联打开不支持参数或工作目录。");
        return OpenWithSystem(path.StartsWith('/') ? path : Path.GetFullPath(path), desktop, findOnPath);
    }

    private static ProcessStartInfo StartInfo(string file) => new() { FileName = file, UseShellExecute = false };

    private static ProcessStartInfo OpenWithSystem(string target, UnixDesktop desktop, Func<string, string?> findOnPath)
    {
        string opener = desktop == UnixDesktop.MacOS ? "/usr/bin/open" :
            findOnPath("xdg-open") ?? throw new NotSupportedException("未找到 xdg-open。");
        var info = StartInfo(opener);
        info.ArgumentList.Add(target);
        return info;
    }

    private static (string File, string Arguments) SplitFirstArgument(string text)
    {
        text = text.Trim();
        bool quoted = false;
        var file = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"') quoted = !quoted;
            else if (char.IsWhiteSpace(c) && !quoted) return (file.ToString(), text[(i + 1)..].TrimStart());
            else file.Append(c);
        }
        if (quoted) throw new ArgumentException("启动目标的引号未闭合。");
        return (file.ToString(), "");
    }
}
