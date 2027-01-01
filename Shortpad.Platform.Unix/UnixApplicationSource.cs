using System.Globalization;
using Shortpad.Platform.Applications;
using Shortpad.Contracts.Launching;

namespace Shortpad.Platform.Unix;

public sealed class UnixApplicationSource : IExecutableApplicationSource
{
    public IEnumerable<ExecutableApplication> ReadRegistered() => [];

    public IEnumerable<ExecutableApplication> ReadStartMenu()
    {
        if (OperatingSystem.IsLinux())
            return ReadDesktopEntries(LinuxDataDirectories(), CultureInfo.CurrentUICulture.Name, ResolveExecutable,
                (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal));
        if (OperatingSystem.IsMacOS())
            return ReadMacApplications(["/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")]);
        return [];
    }

    internal static IEnumerable<ExecutableApplication> ReadDesktopEntries(IEnumerable<string> dataDirectories,
        string locale, Func<string, string?> resolveExecutable, IReadOnlySet<string>? desktops = null)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string data in dataDirectories)
        {
            string root = Path.Combine(data, "applications");
            foreach (string file in EnumerateFiles(root, "*.desktop", 8))
            {
                string id = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '-');
                if (!seen.Add(id)) continue;
                string? content = ReadSmallFile(file);
                if (content == null) continue;
                var entry = DesktopEntryParser.Parse(content, locale, resolveExecutable, desktops);
                if (entry != null) yield return new(entry, Path.GetFullPath(file)) { LaunchKind = LaunchKind.OpenDesktopEntry };
            }
        }
    }

    internal static IEnumerable<ExecutableApplication> ReadMacApplications(IEnumerable<string> roots)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots)
        {
            foreach (string directory in EnumerateDirectories(root, 3))
            {
                if (!directory.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileNameWithoutExtension(directory);
                if (seen.Add(name)) yield return new(name, directory);
            }
        }
    }

    private static IEnumerable<string> LinuxDataDirectories()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string user = Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? "";
        yield return Path.IsPathFullyQualified(user) ? user : Path.Combine(home, ".local", "share");
        string dirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") ?? "";
        if (string.IsNullOrWhiteSpace(dirs)) dirs = "/usr/local/share:/usr/share";
        foreach (string dir in dirs.Split(':', StringSplitOptions.RemoveEmptyEntries))
            if (Path.IsPathFullyQualified(dir)) yield return dir;
    }

    private static string? ResolveExecutable(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\0')) return null;
        IEnumerable<string> paths = Path.IsPathFullyQualified(name) ? [name] :
            (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, name));
        foreach (string path in paths)
        {
            try
            {
                if (!File.Exists(path) || OperatingSystem.IsWindows()) continue;
                if ((File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0)
                    return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    private static string? ReadSmallFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 128 * 1024) return null;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static IEnumerable<string> EnumerateFiles(string root, string pattern, int depth)
    {
        foreach (string directory in EnumerateDirectories(root, depth))
        {
            string[] files;
            try { files = Directory.GetFiles(directory, pattern); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string file in files) yield return file;
        }
    }

    private static IEnumerable<string> EnumerateDirectories(string root, int depth)
    {
        if (!Directory.Exists(root)) yield break;
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        while (pending.TryPop(out var item))
        {
            yield return item.Path;
            if (item.Depth >= depth || item.Path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) continue;
            string[] children;
            try { children = Directory.GetDirectories(item.Path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string child in children)
            {
                try { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Push((child, item.Depth + 1)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
