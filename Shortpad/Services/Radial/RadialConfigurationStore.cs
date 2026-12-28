using System.Security.Cryptography;
using Shortpad.Helpers.Platform;
using System.Text.Json;
using Shortpad.Input;
using System.IO;

namespace Shortpad.Services.Radial;

internal sealed record RadialConfiguration(int Format, long Revision, bool Enabled, int TriggerKey,
    RadialOptions Options, RadialActionRef?[] Global, Dictionary<string, RadialSlot[]> Scenes)
{
    public double Diameter { get; init; } = 300;
    public double FontSize { get; init; } = 12;

    internal static RadialConfiguration Default() => new(5, 0, false, 0, new(12, 20, 10000),
        new RadialActionRef?[RadialGeometry.SlotCount], new(StringComparer.OrdinalIgnoreCase)) { Diameter = 740 };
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
        return new(Upgrade(config), Convert.ToHexString(SHA256.HashData(bytes)));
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
        var next = Upgrade(value) with { Revision = checked(previous.Configuration.Revision + 1) };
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

    internal static RadialConfiguration Upgrade(RadialConfiguration config)
    {
        Validate(config);
        if (config.Format == 5) return config;
        if (config.Format == 4) return config with { Format = 5, Diameter = config.Diameter * (370.0 / 340) };
        config = UpgradeToFour(config);
        return config with { Format = 5, Diameter = config.Diameter * (370.0 / 340) };
    }

    private static RadialConfiguration UpgradeToFour(RadialConfiguration config)
    {
        if (config.Format == 3) return config with { Format = 4, Diameter = config.Diameter * (340.0 / 300) };
        if (config.Format == 2) return config with { Format = 4, Diameter = config.Diameter * 2 * (340.0 / 300) };
        // The original eight directional bindings survive in ring one. Added scene slots inherit;
        // newly added global slots start empty. Loading alone never rewrites the source file.
        var global = new RadialActionRef?[RadialGeometry.SlotCount];
        Array.Copy(config.Global, global, RadialGeometry.Directions);
        var scenes = config.Scenes.ToDictionary(p => p.Key, p =>
        {
            var slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
            Array.Copy(p.Value, slots, RadialGeometry.Directions);
            return slots;
        }, StringComparer.OrdinalIgnoreCase);
        return config with { Format = 4, Diameter = config.Diameter * 2 * (340.0 / 300), Global = global, Scenes = scenes };
    }

    internal static void Validate(RadialConfiguration config)
    {
        int count = config.Format == 1 ? RadialGeometry.Directions : RadialGeometry.SlotCount;
        if (config.Format is not (1 or 2 or 3 or 4 or 5) || config.Revision < 0 || !config.Options.IsValid ||
            !double.IsFinite(config.Diameter) || config.Diameter < (config.Format == 5 ? 440 * (370.0 / 300) : config.Format == 4 ? 440 * (340.0 / 300) : config.Format == 3 ? 440 : 220) ||
            config.Diameter > (config.Format == 5 ? 1200 * (370.0 / 300) : config.Format == 4 ? 1200 * (340.0 / 300) : config.Format == 3 ? 1200 : 600) ||
            !double.IsFinite(config.FontSize) || config.FontSize < 9 || config.FontSize > 24 ||
            config.TriggerKey < 0 && !RadialTriggers.IsMouse(config.TriggerKey) || config.Enabled && config.TriggerKey == 0 ||
            config.Global?.Length != count || config.Scenes == null)
            throw new InvalidDataException("轮盘配置无效。");
        static bool ValidAction(RadialActionRef? a) => a == null ||
            !string.IsNullOrWhiteSpace(a.Table) && a.ButtonId > 0 &&
            (string.IsNullOrEmpty(a.ActionUid) || Guid.TryParseExact(a.ActionUid, "N", out _)) &&
            a.Fingerprint is { Length: 64 } && a.Fingerprint.All(Uri.IsHexDigit) &&
            a.Title != null;
        if (config.Global.Any(a => !ValidAction(a))) throw new InvalidDataException("轮盘动作引用无效。");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, slots) in config.Scenes)
        {
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name) || slots?.Length != count ||
                slots.Any(s => s == null || !Enum.IsDefined(s.Mode) ||
                    (s.Mode == RadialSlotMode.Action ? s.Action == null || !ValidAction(s.Action) : s.Action != null)))
                throw new InvalidDataException("轮盘场景配置无效。");
        }
    }
}
