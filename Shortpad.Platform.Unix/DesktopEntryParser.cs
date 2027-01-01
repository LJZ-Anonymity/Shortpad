namespace Shortpad.Platform.Unix;

internal static class DesktopEntryParser
{
    internal static string? Parse(string text, string? locale,
        Func<string, string?> resolveExecutable, IReadOnlySet<string>? desktops = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        bool inEntry = false;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '[' && line[^1] == ']') { inEntry = line == "[Desktop Entry]"; continue; }
            if (!inEntry) continue;
            int equals = line.IndexOf('=');
            if (equals > 0) values.TryAdd(line[..equals], line[(equals + 1)..]);
        }
        if (values.GetValueOrDefault("Type") != "Application" ||
            IsTrue("Hidden") || IsTrue("NoDisplay")) return null;
        if (values.TryGetValue("OnlyShowIn", out var only) && !MatchesDesktop(only)) return null;
        if (values.TryGetValue("NotShowIn", out var excluded) && MatchesDesktop(excluded)) return null;
        string? name = null;
        if (!string.IsNullOrEmpty(locale))
        {
            string normalized = locale.Replace('-', '_');
            name = values.GetValueOrDefault($"Name[{normalized}]") ??
                values.GetValueOrDefault($"Name[{normalized.Split('_')[0]}]");
        }
        name ??= values.GetValueOrDefault("Name");
        if (string.IsNullOrWhiteSpace(name) ||
            (string.IsNullOrWhiteSpace(values.GetValueOrDefault("Exec")) && !IsTrue("DBusActivatable"))) return null;
        if (values.TryGetValue("TryExec", out var probe) && resolveExecutable(probe) == null) return null;
        // Exec 的参数、字段码和终端语义由桌面环境在启动时处理。
        return UnescapeName(name);

        bool IsTrue(string key) => string.Equals(values.GetValueOrDefault(key), "true", StringComparison.OrdinalIgnoreCase);
        bool MatchesDesktop(string list) => desktops != null && list.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(desktops.Contains);
    }

    private static string UnescapeName(string value) => value.Replace(@"\s", " ").Replace(@"\n", "\n")
        .Replace(@"\t", "\t").Replace(@"\r", "\r").Replace(@"\\", @"\");

}
