namespace Shortpad.Platform.Startup;

public static class AutoStartCommand
{
    public static string Format(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(['"', '\0', '\r', '\n']) >= 0)
            throw new ArgumentException("自启动程序路径无效。", nameof(path));
        return $"\"{path}\" -autorun";
    }

    public static string Parse(string command)
    {
        const string suffix = "\" -autorun";
        if (!command.StartsWith('"') || !command.EndsWith(suffix, StringComparison.Ordinal) || command.Length <= suffix.Length + 1)
            throw new ArgumentException("启动命令格式无效。", nameof(command));
        string path = command[1..^suffix.Length];
        _ = Format(path);
        return path;
    }
}
