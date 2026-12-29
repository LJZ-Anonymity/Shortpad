using System.Text.Json;

namespace Shortpad.Contracts.Models;

public sealed record FileTarget(string Path, string? Arguments = null, string? WorkingDirectory = null);

public static class FileTargets
{
    private const string Prefix = "shortpad-targets:v1:";

    public static string Encode(IReadOnlyList<FileTarget> targets)
    {
        if (targets.Count == 0 || targets.Any(t => string.IsNullOrWhiteSpace(t.Path)))
            throw new ArgumentException("目标路径不能为空。", nameof(targets));
        if (targets.Count == 1 && string.IsNullOrEmpty(targets[0].Arguments) &&
            string.IsNullOrEmpty(targets[0].WorkingDirectory) && !targets[0].Path.StartsWith(Prefix, StringComparison.Ordinal))
            return targets[0].Path;
        return Prefix + JsonSerializer.Serialize(targets);
    }

    public static IReadOnlyList<FileTarget> Decode(string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return [];
        if (!location.StartsWith(Prefix, StringComparison.Ordinal)) return [new(location)];
        var targets = JsonSerializer.Deserialize<FileTarget[]>(location[Prefix.Length..])
            ?? throw new FormatException("目标列表为空。");
        if (targets.Length == 0 || targets.Any(t => t == null || string.IsNullOrWhiteSpace(t.Path)))
            throw new FormatException("目标路径不能为空。");
        return targets;
    }

    public static bool TryDecode(string? location, out IReadOnlyList<FileTarget> targets)
    {
        try
        {
            targets = Decode(location);
            return true;
        }
        catch (JsonException) { }
        catch (FormatException) { }
        targets = [];
        return false;
    }
}
