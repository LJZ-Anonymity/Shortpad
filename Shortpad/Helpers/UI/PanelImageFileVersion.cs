using System.IO;

namespace Shortpad.Helpers.UI;

// 仅在面板外观相关设置变化时比较，避免无关编辑重复解码
// 同一背景。文件元数据也能检测同一路径下的替换。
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
