using System.IO;
using Shortpad.Contracts.Models;
using Shortpad.Plugins;

namespace Shortpad.Services.Mcp;

internal sealed class McpPluginSearchCache(Func<ButtonData, McpVerifiedPlugin?> describe, Func<string, bool>? isEnabled = null)
{
    private sealed record Entry(long Length, long Modified, long Expires, McpVerifiedPlugin Plugin);
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);

    internal McpVerifiedPlugin? Get(ButtonData data)
    {
        if (data.ActionType != ActionType.LoadPlugin || string.IsNullOrWhiteSpace(data.Location) ||
            !Path.IsPathFullyQualified(data.Location) || !string.IsNullOrEmpty(data.Data1) ||
            !string.IsNullOrEmpty(data.Data2) || !string.IsNullOrEmpty(data.Data3)) return null;
        try
        {
            string path = Path.GetFullPath(data.Location);
            if (!(isEnabled?.Invoke(path) ?? PluginAvailabilityStore.Current.IsEnabled(path))) return null;
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            long length = file.Length, modified = file.LastWriteTimeUtc.Ticks, now = Environment.TickCount64;
            lock (gate)
                if (entries.TryGetValue(path, out var entry) && entry.Length == length &&
                    entry.Modified == modified && entry.Expires > now) return entry.Plugin;

            var plugin = describe(data);
            if (plugin is null) return null;
            lock (gate)
            {
                if (entries.Count >= 256) entries.Clear();
                entries[path] = new(length, modified, now + 10_000, plugin);
            }
            return plugin;
        }
        catch (Exception) { return null; }
    }
}
