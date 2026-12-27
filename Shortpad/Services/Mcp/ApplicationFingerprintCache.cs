using System.IO;
using System.Security.Cryptography;

namespace Shortpad.Services.Mcp;

// Search hints only. Execution always reads the file again with useCache=false.
internal sealed class ApplicationFingerprintCache
{
    private const int Capacity = 256;
    private const long LifetimeMs = 15_000;
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private sealed record Entry(long Length, long Modified, long Expires, string Hash);

    internal string Get(string path, bool useCache)
    {
        var info = new FileInfo(path);
        long length = info.Length, modified = info.LastWriteTimeUtc.Ticks;
        long now = Environment.TickCount64;
        if (useCache)
        {
            lock (gate)
                if (entries.TryGetValue(path, out var entry) && entry.Length == length &&
                    entry.Modified == modified && entry.Expires > now) return entry.Hash;
        }
        string hash;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            hash = Convert.ToHexString(SHA256.HashData(stream));
        if (useCache)
        {
            lock (gate)
            {
                if (entries.Count >= Capacity) entries.Clear();
                entries[path] = new(length, modified, now + LifetimeMs, hash);
            }
        }
        return hash;
    }
}
