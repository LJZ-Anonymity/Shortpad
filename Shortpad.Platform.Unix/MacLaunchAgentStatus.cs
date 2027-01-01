using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Shortpad.Platform.Unix;

internal static class MacLaunchAgentStatus
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    internal static bool? ReadDisabled()
    {
        if (!OperatingSystem.IsMacOS()) return null;
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = "/bin/launchctl",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("print-disabled");
            start.ArgumentList.Add("gui/" + GetEffectiveUserId());
            using var process = Process.Start(start);
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(2000))
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                return null;
            }
            if (!Task.WaitAll([output, error], 1000) || process.ExitCode != 0) return null;
            return ParseDisabled(output.Result);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or DllNotFoundException or
            EntryPointNotFoundException or InvalidOperationException or AggregateException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static bool? ParseDisabled(string output)
    {
        var block = Regex.Match(output, @"\Adisabled services\s*=\s*\{(?<body>[^}]*)\}\s*\z", RegexOptions.CultureInvariant);
        if (!block.Success) return null;
        const string label = "io.github.ljz-anonymity.shortpad";
        bool? result = null;
        foreach (string line in block.Groups["body"].Value.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var entry = Regex.Match(line, "^\\s*\"(?<label>[^\"]+)\"\\s*=>\\s*(?<state>true|false|enabled|disabled)\\s*$",
                RegexOptions.CultureInvariant);
            if (!entry.Success) return null;
            if (entry.Groups["label"].Value != label) continue;
            if (result.HasValue) return null;
            result = entry.Groups["state"].Value is "true" or "disabled";
        }
        return result ?? false;
    }
}
