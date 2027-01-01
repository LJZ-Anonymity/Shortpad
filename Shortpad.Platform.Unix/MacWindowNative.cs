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
    [DllImport(AX)] private static extern int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint value);
    [DllImport(AX)] private static extern int AXUIElementPerformAction(nint element, nint action);
    [DllImport(AX)] private static extern int AXUIElementSetAttributeValue(nint element, nint attribute, nint value);

    private static nint Export(string library, string name) =>
        Marshal.ReadIntPtr(NativeLibrary.GetExport(
            Libraries.GetOrAdd(library, static path => new(() => NativeLibrary.Load(path))).Value, name));

    internal static bool IsTrusted() => OperatingSystem.IsMacOS() && AXIsProcessTrusted();

    internal static (uint ProcessId, string Title)? ReadFocusedWindow()
    {
        if (!IsTrusted()) return null;
        nint system = AXUIElementCreateSystemWide(), app = 0, window = 0, title = 0;
        nint appKey = Key("AXFocusedApplication"), windowKey = Key("AXFocusedWindow"), titleKey = Key("AXTitle");
        try
        {
            if (system == 0 || appKey == 0 || windowKey == 0 || titleKey == 0 ||
                AXUIElementCopyAttributeValue(system, appKey, out app) != 0 || app == 0 ||
                AXUIElementGetPid(app, out int pid) != 0 || pid <= 0 ||
                AXUIElementCopyAttributeValue(app, windowKey, out window) != 0 || window == 0 ||
                AXUIElementCopyAttributeValue(window, titleKey, out title) != 0 ||
                String(title) is not { Length: > 0 } name) return null;
            return ((uint)pid, name);
        }
        finally
        {
            foreach (nint value in new[] { title, window, app, titleKey, windowKey, appKey, system })
                if (value != 0) CFRelease(value);
        }
    }

    internal static IReadOnlyList<MacWindowInfo> ReadWindows()
    {
        if (!IsTrusted()) return [];
        nint array = CGWindowListCopyWindowInfo(1 | 16, 0);
        if (array == 0) return [];
        try
        {
            nint idKey = Export(CG, "kCGWindowNumber"), pidKey = Export(CG, "kCGWindowOwnerPID"),
                titleKey = Export(CG, "kCGWindowName"), layerKey = Export(CG, "kCGWindowLayer");
            var result = new List<MacWindowInfo>();
            for (nint i = 0; i < CFArrayGetCount(array); i++)
            {
                nint row = CFArrayGetValueAtIndex(array, i);
                long id = Number(CFDictionaryGetValue(row, idKey)), pid = Number(CFDictionaryGetValue(row, pidKey));
                if (id is <= 0 or > uint.MaxValue || pid is <= 0 or > int.MaxValue ||
                    Number(CFDictionaryGetValue(row, layerKey)) != 0) continue;
                string? title = String(CFDictionaryGetValue(row, titleKey));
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
                AXUIElementCopyAttributeValue(app, windowsKey, out windows) != 0 || windows == 0) return false;
            for (nint i = 0; i < CFArrayGetCount(windows); i++)
            {
                nint window = CFArrayGetValueAtIndex(windows, i);
                if (AXUIElementCopyAttributeValue(window, titleKey, out nint value) != 0) continue;
                try
                {
                    if (String(value) != title) continue;
                    if (match != 0) return false;
                    match = CFRetain(window);
                }
                finally { if (value != 0) CFRelease(value); }
            }
            if (match == 0 || AXUIElementPerformAction(match, raise) != 0) return false;
            return AXUIElementSetAttributeValue(app, front, Export(CF, "kCFBooleanTrue")) == 0;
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
