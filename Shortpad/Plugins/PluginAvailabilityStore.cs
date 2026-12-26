using System.IO;
using System.Text.Json;
using Shortpad.Helpers.Platform;

namespace Shortpad.Plugins;

/// <summary>按插件相对路径保存禁用项。未出现的插件沿用按需加载行为。</summary>
internal sealed class PluginAvailabilityStore
{
    private static readonly object Gate = new();
    private readonly string _root;
    private readonly string _file;

    internal PluginAvailabilityStore(string root, string file)
    {
        _root = Path.GetFullPath(root);
        _file = Path.GetFullPath(file);
    }

    internal static PluginAvailabilityStore Current => new(
        AppPathHelper.PluginFolder, Path.Combine(AppPathHelper.AppDataRoot, "PluginSettings", "disabled.json"));

    internal string GetKey(string path)
    {
        string full = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(_root, full);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(full), ".dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("插件必须位于插件目录内。", nameof(path));
        return relative;
    }

    internal bool IsEnabled(string path)
    {
        string key = GetKey(path);
        lock (Gate) return !Read().Contains(key);
    }

    internal void SetEnabled(string path, bool enabled)
    {
        string key = GetKey(path);
        lock (Gate)
        {
            var disabled = Read();
            if (enabled) disabled.Remove(key); else disabled.Add(key);
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(disabled.OrderBy(x => x)));
                File.Move(temp, _file, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    private HashSet<string> Read()
    {
        if (!File.Exists(_file)) return new(StringComparer.OrdinalIgnoreCase);
        var keys = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_file))
            ?? throw new InvalidDataException("插件启用状态文件无效。");
        return new(keys, StringComparer.OrdinalIgnoreCase);
    }
}
