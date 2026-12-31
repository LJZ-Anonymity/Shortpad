namespace Shortpad.Contracts.Plugins;

// 保持 MCP 验证宿主接口仅限于受支持插件所使用的导入。
public static class PluginSystemImports
{
    private static readonly Dictionary<string, HashSet<string>> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shell32.dll"] = new(StringComparer.Ordinal) { "SHEmptyRecycleBin", "SHUpdateRecycleBinIcon" },
        ["psapi.dll"] = new(StringComparer.Ordinal) { "EmptyWorkingSet" },
        ["kernel32.dll"] = new(StringComparer.Ordinal) { "OpenProcess", "CloseHandle", "GlobalMemoryStatusEx" },
        ["user32.dll"] = new(StringComparer.Ordinal) { "GetForegroundWindow", "GetWindowThreadProcessId" }
    };

    public static bool IsSystemLibrary(string name) => Entries.ContainsKey(name);
    public static bool IsAllowed(string library, string entry) =>
        Entries.TryGetValue(library, out var entries) && entries.Contains(entry);
}
