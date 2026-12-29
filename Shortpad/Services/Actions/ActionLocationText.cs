namespace Shortpad.Services.Actions;

internal static class ActionLocationText
{
    // 只移除包住整个路径的引号，保留带参数的命令行中的引号。
    internal static string Unwrap(string? location)
    {
        if (string.IsNullOrEmpty(location)) return string.Empty;
        if (location[0] == '"' && location.IndexOf('"', 1) == location.Length - 1 && location.Length >= 2)
            return location[1..^1].Trim();
        return location;
    }
}
