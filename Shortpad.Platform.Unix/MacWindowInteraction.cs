using Shortpad.Platform.Interaction;

namespace Shortpad.Platform.Unix;

public sealed class MacWindowInteraction : IWindowInteraction
{
    private readonly Func<(uint ProcessId, string Title)?> focused;
    private readonly Func<IReadOnlyList<OpenWindowTarget>> windows;

    internal MacWindowInteraction(Func<(uint ProcessId, string Title)?> focused,
        Func<IReadOnlyList<OpenWindowTarget>> windows)
    {
        this.focused = focused;
        this.windows = windows;
    }

    public static MacWindowInteraction? TryCreate() => MacWindowSearch.TryCreate() is { } search
        ? new(MacWindowNative.ReadFocusedWindow, () => search.Snapshot(default)) : null;

    public WindowIdentity? CaptureWindow()
    {
        if (focused() is not { } active || active.ProcessId is 0 or > int.MaxValue) return null;
        var matches = windows().Where(w => w.ProcessId == active.ProcessId && w.Title == active.Title).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Handle == 0 || matches[0].ProcessStartUtcTicks is not > 0 ||
            focused() != active) return null;
        return new(matches[0].Handle.ToInt64(), (int)active.ProcessId, matches[0].ProcessStartUtcTicks!.Value);
    }

    // 未能可靠确认具体输入控件时不提供粘贴能力。
    public TextInputTarget? CaptureTextTarget() => null;
    public bool TryRestore(TextInputTarget target) => false;
    public bool IsFocused(TextInputTarget target) => false;
    public bool SupportsPaste(TextInputTarget target) => false;
    public bool TryPaste(TextInputTarget target) => false;
}
