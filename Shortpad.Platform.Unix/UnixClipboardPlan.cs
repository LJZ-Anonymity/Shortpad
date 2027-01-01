using System.Diagnostics;

namespace Shortpad.Platform.Unix;

internal static class UnixClipboardPlan
{
    internal static ProcessStartInfo Create(bool macOS, string? wayland, string? display, Func<string, string?> find)
    {
        string? executable = null;
        string[] arguments = [];
        if (macOS) executable = "/usr/bin/pbcopy";
        else
        {
            if (!string.IsNullOrWhiteSpace(wayland))
            {
                executable = find("wl-copy");
                if (executable is not null) arguments = ["--type", "text/plain;charset=utf-8"];
            }
            if (executable is null && !string.IsNullOrWhiteSpace(display))
            {
                executable = find("xclip");
                if (executable is not null) arguments = ["-selection", "clipboard", "-in"];
                else
                {
                    executable = find("xsel");
                    if (executable is not null) arguments = ["--clipboard", "--input"];
                }
            }
        }
        if (executable is null || (!macOS && !Path.IsPathFullyQualified(executable)))
            throw new PlatformNotSupportedException("未找到当前桌面可用的剪贴板工具。");
        var start = new ProcessStartInfo { FileName = executable, UseShellExecute = false, RedirectStandardInput = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false), CreateNoWindow = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }
}
