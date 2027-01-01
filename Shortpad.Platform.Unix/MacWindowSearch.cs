using Shortpad.Platform.Interaction;

namespace Shortpad.Platform.Unix;

public sealed class MacWindowSearch : IOpenWindowSearch
{
    private readonly Func<CancellationToken, IReadOnlyList<MacWindowInfo>> snapshot;
    private readonly Func<uint, (string Name, long Start)?> identify;
    private readonly Func<uint, string, bool> activate;

    internal MacWindowSearch(Func<CancellationToken, IReadOnlyList<MacWindowInfo>> snapshot,
        Func<uint, (string Name, long Start)?> identify, Func<uint, string, bool> activate)
    {
        this.snapshot = snapshot;
        this.identify = identify;
        this.activate = activate;
    }

    public static MacWindowSearch? TryCreate() => OperatingSystem.IsMacOS() && MacWindowNative.IsTrusted()
        ? new(MacWindowNative.ReadWindows, Identify, MacWindowNative.Activate) : null;

    public IReadOnlyList<OpenWindowTarget> Snapshot(CancellationToken token)
    {
        if (token.IsCancellationRequested) return [];
        var result = new List<OpenWindowTarget>();
        var seen = new HashSet<uint>();
        var processes = new Dictionary<uint, (string Name, long Start)?>();
        foreach (var window in snapshot(token))
        {
            if (token.IsCancellationRequested) return [];
            if (window.Id == 0 || window.ProcessId == 0 || window.ProcessId == Environment.ProcessId ||
                string.IsNullOrWhiteSpace(window.Title) || !seen.Add(window.Id)) continue;
            if (!processes.TryGetValue(window.ProcessId, out var process))
                processes[window.ProcessId] = process = identify(window.ProcessId);
            if (process is not { Start: > 0 } p) continue;
            result.Add(new((nint)window.Id, window.ProcessId, window.Title, p.Name) { ProcessStartUtcTicks = p.Start });
        }
        return token.IsCancellationRequested ? [] : result;
    }

    public OpenWindowTarget? Read(nint handle) => handle == 0 ? null :
        Snapshot(default).FirstOrDefault(w => w.Handle == handle);

    public bool Activate(OpenWindowTarget target)
    {
        // 窗口号可能被复用，激活前重新核对进程、启动时间和标题。
        if (target.ProcessStartUtcTicks is not > 0) return false;
        var windows = Snapshot(default);
        return windows.Contains(target) &&
            windows.Count(w => w.ProcessId == target.ProcessId && w.Title == target.Title) == 1 &&
            activate(target.ProcessId, target.Title);
    }

    private static (string Name, long Start)? Identify(uint pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(checked((int)pid));
            return (process.ProcessName, process.StartTime.ToUniversalTime().Ticks);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or OverflowException) { return null; }
    }
}

internal sealed record MacWindowInfo(uint Id, uint ProcessId, string Title);
