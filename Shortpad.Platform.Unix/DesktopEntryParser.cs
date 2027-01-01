namespace Shortpad.Platform.Unix;

internal static class DesktopEntryParser
{
    internal static (string Name, string Executable)? Parse(string text, string? locale,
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
            IsTrue("Hidden") || IsTrue("NoDisplay") || IsTrue("Terminal")) return null;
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
        if (string.IsNullOrWhiteSpace(name) || !values.TryGetValue("Exec", out var exec)) return null;
        if (values.TryGetValue("TryExec", out var probe) && resolveExecutable(probe) == null) return null;
        var tokens = SplitExec(exec);
        if (tokens == null || tokens.Count == 0 || tokens.Skip(1).Any(t => t is not ("%f" or "%F" or "%u" or "%U"))) return null;
        if (tokens[0].Contains('%')) return null;
        string? path = resolveExecutable(tokens[0]);
        return path == null ? null : (UnescapeName(name), path);

        bool IsTrue(string key) => string.Equals(values.GetValueOrDefault(key), "true", StringComparison.OrdinalIgnoreCase);
        bool MatchesDesktop(string list) => desktops != null && list.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(desktops.Contains);
    }

    private static string UnescapeName(string value) => value.Replace(@"\s", " ").Replace(@"\n", "\n")
        .Replace(@"\t", "\t").Replace(@"\r", "\r").Replace(@"\\", @"\");

    private static List<string>? SplitExec(string value)
    {
        var tokens = new List<string>();
        var token = new System.Text.StringBuilder();
        bool quoted = false, started = false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '"') { quoted = !quoted; started = true; }
            else if (c == '\\')
            {
                if (++i >= value.Length || value[i] is not ('"' or '\\' or '`' or '$' or ' ')) return null;
                token.Append(value[i]); started = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (started) { tokens.Add(token.ToString()); token.Clear(); started = false; }
            }
            else { token.Append(c); started = true; }
        }
        if (quoted) return null;
        if (started) tokens.Add(token.ToString());
        return tokens;
    }
}
