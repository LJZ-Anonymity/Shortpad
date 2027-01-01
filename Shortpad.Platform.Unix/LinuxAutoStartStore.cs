using System.Text;
using Shortpad.Platform.Startup;

namespace Shortpad.Platform.Unix;

public sealed class LinuxAutoStartStore : IAutoStartStore
{
    private readonly string _file;

    public LinuxAutoStartStore(string configHome)
    {
        if (!Path.IsPathFullyQualified(configHome)) throw new ArgumentException("配置目录必须为绝对路径。", nameof(configHome));
        _file = Path.Combine(configHome, "autostart", "io.github.ljz-anonymity.shortpad.desktop");
    }

    public static LinuxAutoStartStore ForCurrentUser()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        string? config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(config) || !Path.IsPathFullyQualified(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return new LinuxAutoStartStore(config);
    }

    public (string? Command, bool? Disabled) Read()
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(_file); }
        catch (FileNotFoundException) { return (null, null); }
        catch (DirectoryNotFoundException) { return (null, null); }
        if ((attributes & FileAttributes.ReparsePoint) != 0 || new FileInfo(_file).Length > 16384)
            throw new IOException("自启动文件无法确认，未修改。");
        string content = File.ReadAllText(_file, Encoding.UTF8);
        string? encoded = content.Split('\n').Select(x => x.TrimEnd('\r'))
            .FirstOrDefault(x => x.StartsWith("X-Shortpad-Executable=", StringComparison.Ordinal))?
            .Substring("X-Shortpad-Executable=".Length);
        if (encoded is null) throw new IOException("自启动文件不属于 Shortpad，未修改。");
        string path;
        try { path = Encoding.UTF8.GetString(Convert.FromBase64String(encoded)); }
        catch (FormatException) { throw new IOException("自启动文件格式无法识别。"); }
        ValidatePath(path);
        bool disabled = content == Render(path, true);
        if (!disabled && content != Render(path, false)) throw new IOException("自启动文件已被修改，未覆盖。");
        return (AutoStartCommand.Format(path), disabled);
    }

    public void Write(string? command)
    {
        var previous = Read();
        if (command is null)
        {
            if (previous.Command is not null) File.Delete(_file);
            return;
        }
        string path = AutoStartCommand.Parse(command);
        ValidatePath(path);
        if (previous.Disabled == true) throw new IOException("自启动项已被禁用，请先在桌面启动设置中启用。");
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(Render(path, false));
            if (Read() != previous) throw new IOException("自启动文件已改变，请重试。");
            File.Move(temp, _file, overwrite: previous.Command is not null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static void ValidatePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(['"', '\0', '\r', '\n', '=']) >= 0)
            throw new ArgumentException("自启动程序路径无效。");
    }

    private static string Render(string path, bool disabled)
    {
        string quoted = path.Replace("\\", "\\\\").Replace("$", "\\$").Replace("`", "\\`");
        quoted = quoted.Replace("\\", "\\\\").Replace("%", "%%");
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(path));
        return $"[Desktop Entry]\nType=Application\nName=Shortpad\nExec=\"{quoted}\" -autorun\n" +
               $"Hidden={(disabled ? "true" : "false")}\nX-Shortpad-Executable={encoded}\n";
    }
}
