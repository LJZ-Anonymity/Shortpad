namespace Shortpad.Contracts.Plugins;

// Keep the MCP verified-host surface limited to imports used by the supported plugins.
public static class PluginSystemImports
{
    private static readonly Dictionary<string, HashSet<string>> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shell32.dll"] = new(StringComparer.Ordinal) { "SHEmptyRecycleBin", "SHUpdateRecycleBinIcon" },
        ["psapi.dll"] = new(StringComparer.Ordinal) { "EmptyWorkingSet" },
        ["kernel32.dll"] = new(StringComparer.Ordinal) { "OpenProcess", "CloseHandle" },
        ["user32.dll"] = new(StringComparer.Ordinal) { "GetForegroundWindow", "GetWindowThreadProcessId" }
    };

    public static bool IsSystemLibrary(string name) => Entries.ContainsKey(name);
    public static bool IsAllowed(string library, string entry) =>
        Entries.TryGetValue(library, out var entries) && entries.Contains(entry);
}
