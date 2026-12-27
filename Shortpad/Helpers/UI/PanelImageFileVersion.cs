using System.IO;

namespace Shortpad.Helpers.UI;

// Compare only when appearance settings change, so unrelated edits do not decode
// the same background again. File metadata also detects replacement at one path.
internal readonly record struct PanelImageFileVersion(string Path, bool Exists, long Length, DateTime LastWriteUtc)
{
    internal static PanelImageFileVersion? Read(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return new("", false, 0, default);
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new(path, true, file.Length, file.LastWriteTimeUtc) : new(path, false, 0, default);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
