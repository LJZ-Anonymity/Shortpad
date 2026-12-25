using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Shortpad.Helpers.Platform;
using Shortpad.Input;

namespace Shortpad.Services.Radial;

internal sealed record RadialConfiguration(int Format, long Revision, bool Enabled, int TriggerKey,
    RadialOptions Options, RadialActionRef?[] Global, Dictionary<string, RadialSlot[]> Scenes)
{
    internal static RadialConfiguration Default() => new(1, 0, false, 0, new(12, 20, 10000),
        new RadialActionRef?[8], new(StringComparer.OrdinalIgnoreCase));
}

internal sealed record RadialConfigurationSnapshot(RadialConfiguration Configuration, string? ETag);

// The host chooses the path. No file is read or written until explicitly requested.
internal sealed class RadialConfigurationStore(string path)
{
    private const int MaxBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal static RadialConfigurationStore ForCurrentUser() =>
        new(Path.Combine(AppPathHelper.AppDataRoot, "Radial", "configuration.json"));

    internal RadialConfigurationSnapshot Load()
    {
        if (!File.Exists(path)) return new(RadialConfiguration.Default(), null);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaxBytes) throw new InvalidDataException("轮盘配置过大。");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        var config = JsonSerializer.Deserialize<RadialConfiguration>(bytes, Json)
            ?? throw new InvalidDataException("轮盘配置为空。");
        Validate(config);
        return new(config, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal RadialConfigurationSnapshot Save(RadialConfiguration value, string? expectedETag)
    {
        Validate(value);
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        // A separate lock file serializes cooperating writers across processes.
        using var writeLock = new FileStream(fullPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var previous = Load();
        if (previous.ETag != expectedETag) throw new InvalidOperationException("轮盘配置已更改，请重新载入。");
        var next = value with { Revision = checked(previous.Configuration.Revision + 1) };
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(next, Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("轮盘配置过大。");
        string temp = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, fullPath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return new(next, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal static void Validate(RadialConfiguration config)
    {
        if (config.Format != 1 || config.Revision < 0 || !config.Options.IsValid ||
            config.TriggerKey < 0 || config.Enabled && config.TriggerKey == 0 ||
            config.Global?.Length != 8 || config.Scenes == null)
            throw new InvalidDataException("轮盘配置无效。");
        static bool ValidAction(RadialActionRef? a) => a == null ||
            !string.IsNullOrWhiteSpace(a.Table) && a.ButtonId > 0 &&
            a.Fingerprint is { Length: 64 } && a.Fingerprint.All(Uri.IsHexDigit) &&
            a.Title != null;
        if (config.Global.Any(a => !ValidAction(a))) throw new InvalidDataException("轮盘动作引用无效。");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, slots) in config.Scenes)
        {
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name) || slots?.Length != 8 ||
                slots.Any(s => s == null || !Enum.IsDefined(s.Mode) ||
                    (s.Mode == RadialSlotMode.Action ? s.Action == null || !ValidAction(s.Action) : s.Action != null)))
                throw new InvalidDataException("轮盘场景配置无效。");
        }
    }
}
