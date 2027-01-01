using System.Globalization;
using System.Text.RegularExpressions;
using Shortpad.Platform.Interaction;

namespace Shortpad.Platform.Unix;

/// <summary>仅捕获本机 X11 活动窗口；无法确认控件身份时不支持粘贴。</summary>
public sealed class UnixX11WindowInteraction : IWindowInteraction
{
    private static readonly Regex ActiveWindow = new(
        @"^_NET_ACTIVE_WINDOW\(WINDOW\):\s*window id #\s*0x(?<id>[0-9a-fA-F]+)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private readonly Func<nint?> readActive;
    private readonly Func<nint, OpenWindowTarget?> readWindow;

    internal UnixX11WindowInteraction(Func<nint?> readActive, Func<nint, OpenWindowTarget?> readWindow)
    {
        this.readActive = readActive;
        this.readWindow = readWindow;
    }

    public static UnixX11WindowInteraction? TryCreate()
    {
        if (!File.Exists("/usr/bin/xprop") || UnixX11WindowSearch.TryCreate() is not { } search) return null;
        return new(() => ParseActiveWindow(UnixX11WindowSearch.Run("/usr/bin/xprop",
            ["-root", "_NET_ACTIVE_WINDOW"], CancellationToken.None)), search.Read);
    }

    public WindowIdentity? CaptureWindow()
    {
        if (readActive() is not { } handle || readWindow(handle) is not { } window ||
            window.Handle != handle || window.ProcessId == 0 || window.ProcessId > int.MaxValue ||
            window.ProcessStartUtcTicks is not > 0 || readActive() != handle) return null;
        return new(handle.ToInt64(), (int)window.ProcessId, window.ProcessStartUtcTicks.Value);
    }

    internal static nint? ParseActiveWindow(string? output)
    {
        if (output == null) return null;
        var match = ActiveWindow.Match(output);
        return match.Success && uint.TryParse(match.Groups["id"].Value, NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out uint id) && id != 0 ? (nint)(nuint)id : null;
    }

    public TextInputTarget? CaptureTextTarget() => null;
    public bool TryRestore(TextInputTarget target) => false;
    public bool IsFocused(TextInputTarget target) => false;
    public bool SupportsPaste(TextInputTarget target) => false;
    public bool TryPaste(TextInputTarget target) => false;
}
