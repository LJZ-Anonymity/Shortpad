using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

public static class ActionLaunchPlan
{
    public static LaunchRequest Create(ButtonData data, LaunchKind kind) => new()
    {
        Kind = kind,
        Location = data.Location ?? string.Empty,
        WebsiteMode = int.TryParse(data.Data1, out var mode) ? mode : 0,
        BrowserPath = kind == LaunchKind.OpenWebsite ? data.Data2 : null,
        RunAsAdmin = string.Equals(data.Data1, "True", StringComparison.OrdinalIgnoreCase),
        WindowStyle = int.TryParse(data.Data3, out var style) ? (WindowShowStyle)style : WindowShowStyle.Normal,
        TryActivateExistingWindow = string.Equals(data.Data2, "true", StringComparison.OrdinalIgnoreCase)
    };

    public static IReadOnlyList<FileTarget> ReadFileTargets(string? location)
    {
        if (!FileTargets.TryDecode(location, out var targets) || targets.Count == 0)
            throw new FormatException("文件目标为空或格式无效。");
        return targets;
    }

    public static LaunchRequest ForTarget(LaunchRequest request, FileTarget target, bool literalLocation) => request with
    {
        Location = target.Path,
        Arguments = target.Arguments,
        WorkingDirectory = target.WorkingDirectory,
        LiteralLocation = literalLocation
    };
}
