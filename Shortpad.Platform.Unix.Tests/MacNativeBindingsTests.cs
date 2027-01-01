using System.Runtime.InteropServices;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class MacNativeBindingsTests
{
    [Fact]
    public void MacFrameworksExposeRequiredSymbols()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var frameworks = new Dictionary<string, string[]>
        {
            ["CoreFoundation"] = ["CFArrayGetCount", "CFDictionaryGetValue", "CFStringGetCString", "kCFBooleanTrue"],
            ["CoreGraphics"] = ["CGWindowListCopyWindowInfo", "CGRectMakeWithDictionaryRepresentation",
                "kCGWindowNumber", "kCGWindowOwnerPID", "kCGWindowName", "kCGWindowLayer", "kCGWindowBounds"],
            ["ApplicationServices"] = ["AXIsProcessTrusted", "AXUIElementCreateSystemWide",
                "AXUIElementSetMessagingTimeout", "AXUIElementCopyAttributeValue", "AXValueGetValue",
                "AXUIElementPerformAction", "AXUIElementSetAttributeValue"]
        };
        foreach (var (framework, symbols) in frameworks)
        {
            nint library = NativeLibrary.Load($"/System/Library/Frameworks/{framework}.framework/{framework}");
            try
            {
                foreach (string symbol in symbols) Assert.True(NativeLibrary.TryGetExport(library, symbol, out _), symbol);
            }
            finally { NativeLibrary.Free(library); }
        }
        _ = Shortpad.Platform.Unix.MacWindowNative.IsTrusted();
    }
}
