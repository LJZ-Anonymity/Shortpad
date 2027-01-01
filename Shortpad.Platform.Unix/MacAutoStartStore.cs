using System.Text;
using System.Xml;
using System.Xml.Linq;
using Shortpad.Platform.Startup;

namespace Shortpad.Platform.Unix;

public sealed class MacAutoStartStore : IAutoStartStore
{
    private const string Label = "io.github.ljz-anonymity.shortpad";
    private readonly string _file;
    private readonly Func<bool?>? _readDisabled;

    internal MacAutoStartStore(string launchAgentsDirectory) : this(launchAgentsDirectory, null) { }

    internal MacAutoStartStore(string launchAgentsDirectory, Func<bool?>? readDisabled)
    {
        if (!Path.IsPathFullyQualified(launchAgentsDirectory)) throw new ArgumentException("启动目录必须为绝对路径。", nameof(launchAgentsDirectory));
        _file = Path.Combine(launchAgentsDirectory, Label + ".plist");
        _readDisabled = readDisabled;
    }

    public static MacAutoStartStore ForCurrentUser()
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        return new MacAutoStartStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"),
            MacLaunchAgentStatus.ReadDisabled);
    }

    public (string? Command, bool? Disabled) Read()
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(_file); }
        catch (FileNotFoundException) { return (null, _readDisabled?.Invoke()); }
        catch (DirectoryNotFoundException) { return (null, _readDisabled?.Invoke()); }
        if ((attributes & FileAttributes.ReparsePoint) != 0 || new FileInfo(_file).Length > 16384)
            throw new IOException("自启动文件无法确认，未修改。");
        string content = File.ReadAllText(_file, Encoding.UTF8);
        try
        {
            using var reader = XmlReader.Create(new StringReader(content), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 16384,
                XmlResolver = null
            });
            var document = XDocument.Load(reader);
            var dict = document.Root?.Element("dict");
            var values = dict?.Element("array")?.Elements("string").Select(e => e.Value).ToArray();
            if (values is not { Length: 2 } || values[1] != "-autorun" || content != Render(values[0]))
                throw new IOException("自启动文件不属于 Shortpad 或已被修改，未覆盖。");
            return (AutoStartCommand.Format(values[0]), _readDisabled?.Invoke());
        }
        catch (XmlException ex) { throw new IOException("自启动文件格式无法识别，未修改。", ex); }
    }

    public void Write(string? command)
    {
        var previous = Read();
        if (command is null)
        {
            if (previous.Command is not null) File.Delete(_file);
            return;
        }
        if (_readDisabled is not null && previous.Disabled is not false)
            throw new IOException("无法确认启动项已启用，请检查 macOS 启动设置。");
        string path = AutoStartCommand.Parse(command);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(Render(path));
            if (Read() != previous) throw new IOException("自启动文件已改变，请重试。");
            File.Move(temp, _file, overwrite: previous.Command is not null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string Render(string path) => new XElement("plist", new XAttribute("version", "1.0"),
        new XElement("dict", new XElement("key", "Label"), new XElement("string", Label),
            new XElement("key", "ProgramArguments"), new XElement("array", new XElement("string", path), new XElement("string", "-autorun")),
            new XElement("key", "RunAtLoad"), new XElement("true"))).ToString(SaveOptions.DisableFormatting);
}
