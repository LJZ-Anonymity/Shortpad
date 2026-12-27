using System.Diagnostics;

namespace Shortpad.Platform.Launching;

/// <summary>Builds a native terminal launch without depending on the UI framework.</summary>
public static class TerminalCommand
{
    public static bool IsValid(string? command) =>
        !string.IsNullOrWhiteSpace(command) && !command.Contains('\0') &&
        !command.Contains('\n') && !command.Contains('\r');

    public static ProcessStartInfo Create(string command, bool runAsAdmin)
    {
        if (OperatingSystem.IsWindows())
            return CreateWindows(command, runAsAdmin, Environment.SystemDirectory);
        if (OperatingSystem.IsMacOS())
            return CreateMacOS(command, runAsAdmin);
        if (OperatingSystem.IsLinux())
        {
            foreach (string name in new[] { "x-terminal-emulator", "gnome-terminal", "konsole", "xterm" })
            {
                string? path = (Environment.GetEnvironmentVariable("PATH") ?? "")
                    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                    .Where(dir => Path.IsPathFullyQualified(dir))
                    .Select(dir => Path.Combine(dir, name)).FirstOrDefault(File.Exists);
                if (path != null) return CreateLinux(command, runAsAdmin, path, name == "gnome-terminal");
            }
            throw new PlatformNotSupportedException("未找到支持的终端，请安装 x-terminal-emulator、gnome-terminal、konsole 或 xterm。");
        }
        throw new PlatformNotSupportedException("当前系统不支持终端启动。");
    }

    public static ProcessStartInfo CreateWindows(string command, bool runAsAdmin, string systemDirectory)
    {
        Validate(command);
        return new ProcessStartInfo
        {
            FileName = Path.Combine(systemDirectory, "cmd.exe"),
            Arguments = "/d /s /c \"" + command + " & echo. & pause\"",
            UseShellExecute = true,
            Verb = runAsAdmin ? "runas" : "open"
        };
    }

    public static ProcessStartInfo CreateLinux(string command, bool runAsAdmin, string terminal, bool gnome)
    {
        Validate(command);
        var info = new ProcessStartInfo { FileName = terminal, UseShellExecute = false };
        info.ArgumentList.Add(gnome ? "--" : "-e");
        info.ArgumentList.Add("/bin/sh");
        info.ArgumentList.Add("-c");
        // Keep the terminal open after completion. The command is passed as an argument.
        info.ArgumentList.Add((runAsAdmin ? "sudo -- /bin/sh -c \"$1\"" : "/bin/sh -c \"$1\"") +
            "; result=$?; printf '\\nExit code: %s\\nPress Enter to close...' \"$result\"; read answer");
        info.ArgumentList.Add("shortpad");
        info.ArgumentList.Add(command);
        return info;
    }

    public static ProcessStartInfo CreateMacOS(string command, bool runAsAdmin)
    {
        Validate(command);
        string quoted = "'" + command.Replace("'", "'\\''") + "'";
        string terminalCommand = (runAsAdmin ? "sudo " : "") + "/bin/sh -c " + quoted;
        var info = new ProcessStartInfo { FileName = "/usr/bin/osascript", UseShellExecute = false };
        info.ArgumentList.Add("-e");
        info.ArgumentList.Add("on run argv\n tell application \"Terminal\"\n activate\n do script (item 1 of argv)\n end tell\nend run");
        info.ArgumentList.Add(terminalCommand);
        return info;
    }

    private static void Validate(string command)
    {
        if (!IsValid(command)) throw new ArgumentException("请输入单行命令。", nameof(command));
    }
}