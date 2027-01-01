using System.Runtime.InteropServices;
using System.Text;

namespace Shortpad.Platform.Unix;

internal static class MacWindowNative
{
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string AX = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const uint Utf8 = 0x08000100;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<nint>> Libraries = new();

    [DllImport(AX)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();
    [DllImport(CG)] private static extern nint CGWindowListCopyWindowInfo(uint option, uint relativeTo);
    [DllImport(CG)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRectMakeWithDictionaryRepresentation(nint dictionary, out WindowRect rect);
    [DllImport(CF)] private static extern nint CFArrayGetCount(nint array);
    [DllImport(CF)] private static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(CF)] private static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CF)] private static extern nuint CFGetTypeID(nint value);
    [DllImport(CF)] private static extern nuint CFNumberGetTypeID();
    [DllImport(CF)] private static extern nuint CFStringGetTypeID();
    [DllImport(CF)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFNumberGetValue(nint value, int type, out long result);
    [DllImport(CF)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFStringGetCString(nint value, byte[] buffer, nint size, uint encoding);
    [DllImport(CF)] private static extern nint CFStringCreateWithCString(nint allocator,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value, uint encoding);
    [DllImport(CF)] private static extern nint CFRetain(nint value);
    [DllImport(CF)] private static extern void CFRelease(nint value);
    [DllImport(AX)] private static extern nint AXUIElementCreateApplication(int pid);
    [DllImport(AX)] private static extern nint AXUIElementCreateSystemWide();
    [DllImport(AX)] private static extern int AXUIElementGetPid(nint element, out int pid);
    [DllImport(AX)] private static extern int AXUIElementSetMessagingTimeout(nint element, float timeout);
    [DllImport(AX)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXValueGetValue(nint value, int type, out WindowPoint point);
    [DllImport(AX, EntryPoint = "AXValueGetValue")] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXSizeGetValue(nint value, int type, out WindowSize size);
    [DllImport(AX)] private static extern int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint value);
    [DllImport(AX)] private static extern int AXUIElementPerformAction(nint element, nint action);
    [DllImport(AX)] private static extern int AXUIElementSetAttributeValue(nint element, nint attribute, nint value);

    private static nint Export(string library, string name) =>
        Marshal.ReadIntPtr(NativeLibrary.GetExport(
            Libraries.GetOrAdd(library, static path => new(() => NativeLibrary.Load(path))).Value, name));

    internal static bool IsTrusted() => OperatingSystem.IsMacOS() && AXIsProcessTrusted();

    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowPoint { public double X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowSize { public double Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct WindowRect { public WindowPoint Origin; public WindowSize Size; }

    internal static string? MatchTitle(WindowRect bounds, IReadOnlyList<(WindowRect Bounds, string Title)> windows)
    {
        static bool Near(double a, double b) => double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a - b) <= 1;
        var matches = windows.Where(w => Near(bounds.Origin.X, w.Bounds.Origin.X) &&
            Near(bounds.Origin.Y, w.Bounds.Origin.Y) && Near(bounds.Size.Width, w.Bounds.Size.Width) &&
            Near(bounds.Size.Height, w.Bounds.Size.Height) && !string.IsNullOrWhiteSpace(w.Title)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0].Title : null;
    }

    private static IReadOnlyList<(WindowRect Bounds, string Title)> ReadAccessibilityWindows(uint pid, CancellationToken token)
    {
        nint app = AXUIElementCreateApplication((int)pid);
        nint windowsKey = Key("AXWindows"), titleKey = Key("AXTitle"), positionKey = Key("AXPosition"),
            sizeKey = Key("AXSize"), windows = 0;
        try
        {
            if (app == 0 || windowsKey == 0 || titleKey == 0 || positionKey == 0 || sizeKey == 0) return [];
            AXUIElementSetMessagingTimeout(app, 0.5f);
            if (AXUIElementCopyAttributeValue(app, windowsKey, out windows) != 0 || windows == 0) return [];
            var result = new List<(WindowRect, string)>();
            for (nint i = 0; i < CFArrayGetCount(windows); i++)
            {
                if (token.IsCancellationRequested) return [];
                nint window = CFArrayGetValueAtIndex(windows, i), title = 0, position = 0, size = 0;
                try
                {
                    AXUIElementSetMessagingTimeout(window, 0.5f);
                    if (AXUIElementCopyAttributeValue(window, titleKey, out title) != 0 ||
                        String(title) is not { Length: > 0 } name ||
                        AXUIElementCopyAttributeValue(window, positionKey, out position) != 0 || position == 0 ||
                        AXUIElementCopyAttributeValue(window, sizeKey, out size) != 0 || size == 0 ||
                        !AXValueGetValue(position, 1, out var point) || !AXSizeGetValue(size, 2, out var dimensions)) continue;
                    result.Add((new() { Origin = point, Size = dimensions }, name));
                }
                finally
                {
                    foreach (nint value in new[] { size, position, title }) if (value != 0) CFRelease(value);
                }
            }
            return result;
        }
        finally
        {
            foreach (nint value in new[] { windows, sizeKey, positionKey, titleKey, windowsKey, app })
                if (value != 0) CFRelease(value);
        }
    }

    internal static (uint ProcessId, string Title)? ReadFocusedWindow()
    {
        if (!IsTrusted()) return null;
        nint system = AXUIElementCreateSystemWide(), app = 0, window = 0, title = 0;
        nint appKey = Key("AXFocusedApplication"), windowKey = Key("AXFocusedWindow"), titleKey = Key("AXTitle");
        try
        {
            if (system == 0 || appKey == 0 || windowKey == 0 || titleKey == 0 ||
                AXUIElementCopyAttributeValue(system, appKey, out app) != 0 || app == 0 ||
                AXUIElementGetPid(app, out int pid) != 0 || pid <= 0) return null;
            AXUIElementSetMessagingTimeout(app, 0.5f);
            if (AXUIElementCopyAttributeValue(app, windowKey, out window) != 0 || window == 0) return null;
            AXUIElementSetMessagingTimeout(window, 0.5f);
            if (AXUIElementCopyAttributeValue(window, titleKey, out title) != 0 ||
                String(title) is not { Length: > 0 } name) return null;
            return ((uint)pid, name);
        }
        finally
        {
            foreach (nint value in new[] { title, window, app, titleKey, windowKey, appKey, system })
                if (value != 0) CFRelease(value);
        }
    }

    internal static IReadOnlyList<MacWindowInfo> ReadWindows(CancellationToken token)
    {
        if (token.IsCancellationRequested || !IsTrusted()) return [];
        nint array = CGWindowListCopyWindowInfo(1 | 16, 0);
        if (array == 0) return [];
        try
        {
            nint idKey = Export(CG, "kCGWindowNumber"), pidKey = Export(CG, "kCGWindowOwnerPID"),
                titleKey = Export(CG, "kCGWindowName"), layerKey = Export(CG, "kCGWindowLayer"),
                boundsKey = Export(CG, "kCGWindowBounds");
            var result = new List<MacWindowInfo>();
            var accessibility = new Dictionary<uint, IReadOnlyList<(WindowRect Bounds, string Title)>>();
            for (nint i = 0; i < CFArrayGetCount(array); i++)
            {
                if (token.IsCancellationRequested) return [];
                nint row = CFArrayGetValueAtIndex(array, i);
                long id = Number(CFDictionaryGetValue(row, idKey)), pid = Number(CFDictionaryGetValue(row, pidKey));
                if (id is <= 0 or > uint.MaxValue || pid is <= 0 or > int.MaxValue ||
                    Number(CFDictionaryGetValue(row, layerKey)) != 0) continue;
                string? title = String(CFDictionaryGetValue(row, titleKey));
                if (string.IsNullOrWhiteSpace(title))
                {
                    nint bounds = CFDictionaryGetValue(row, boundsKey);
                    if (bounds == 0 || !CGRectMakeWithDictionaryRepresentation(bounds, out var rect)) continue;
                    if (!accessibility.TryGetValue((uint)pid, out var windows))
                        accessibility[(uint)pid] = windows = ReadAccessibilityWindows((uint)pid, token);
                    title = MatchTitle(rect, windows);
                }
                if (!string.IsNullOrWhiteSpace(title)) result.Add(new((uint)id, (uint)pid, title));
            }
            return result;
        }
        finally { CFRelease(array); }
    }

    internal static bool Activate(uint pid, string title)
    {
        if (!IsTrusted() || pid is 0 or > int.MaxValue) return false;
        nint app = AXUIElementCreateApplication((int)pid);
        nint windowsKey = Key("AXWindows"), titleKey = Key("AXTitle"), raise = Key("AXRaise"),
            front = Key("AXFrontmost"), windows = 0, match = 0;
        try
        {
            if (app == 0 || windowsKey == 0 || titleKey == 0 || raise == 0 || front == 0 ||
                AXUIElementSetMessagingTimeout(app, 0.5f) != 0 ||
                AXUIElementCopyAttributeValue(app, windowsKey, out windows) != 0 || windows == 0) return false;
            for (nint i = 0; i < CFArrayGetCount(windows); i++)
            {
                nint window = CFArrayGetValueAtIndex(windows, i);
                AXUIElementSetMessagingTimeout(window, 0.5f);
                if (AXUIElementCopyAttributeValue(window, titleKey, out nint value) != 0) continue;
                try
                {
                    if (String(value) != title) continue;
                    if (match != 0) return false;
                    match = CFRetain(window);
                }
                finally { if (value != 0) CFRelease(value); }
            }
            if (match == 0) return false;
            AXUIElementSetMessagingTimeout(match, 0.5f);
            if (AXUIElementPerformAction(match, raise) != 0 ||
                AXUIElementSetAttributeValue(app, front, Export(CF, "kCFBooleanTrue")) != 0) return false;
            return ReadFocusedWindow() == (pid, title);
        }
        finally
        {
            foreach (nint value in new[] { match, windows, front, raise, titleKey, windowsKey, app })
                if (value != 0) CFRelease(value);
        }
    }

    private static nint Key(string value) => CFStringCreateWithCString(0, value, Utf8);
    private static long Number(nint value) => value != 0 && CFGetTypeID(value) == CFNumberGetTypeID() &&
        CFNumberGetValue(value, 4, out long number) ? number : -1;
    private static string? String(nint value)
    {
        if (value == 0 || CFGetTypeID(value) != CFStringGetTypeID()) return null;
        var buffer = new byte[16384];
        if (!CFStringGetCString(value, buffer, buffer.Length, Utf8)) return null;
        int end = Array.IndexOf(buffer, (byte)0);
        return end < 0 ? null : Encoding.UTF8.GetString(buffer, 0, end);
    }
}
