<#
.SYNOPSIS
    测量 Shortpad 性能基线（PERF-02）：冷启动、呼出、设置窗口开关、空闲 CPU 与内存。

.DESCRIPTION
    脚本会复制 Release 输出到临时目录，在独立数据目录中启动 Shortpad，不修改或占用正式数据。
    测量过程会向系统发送 Ctrl 按键（Shortpad 默认“Ctrl 呼出”），并调用设置按钮 UI Automation，
    请在无人使用电脑时运行，并保证前台不是全屏程序/黑名单程序。运行前请关闭所有 Shortpad 实例。

    指标定义：
      - 冷启动：同时记录日志“启动初始化完成”、主窗口创建、以及预创建隐藏完成三个时刻。
      - 呼出：从松开 Ctrl（按下保持 10ms 后松开）到主窗口可被命中（WindowFromPoint 命中主窗口）的耗时。
      - 设置窗口开关：UI Automation Invoke 设置按钮到窗口可见；WM_CLOSE 到窗口不再可见。
      - 空闲 CPU：隐藏主窗口并预热 WarmupSeconds 后，再静置 IdleSeconds，取进程 TotalProcessorTime 增量 / 实际经过时间。
      - 工作集/私有内存：Process.WorkingSet64 / PrivateMemorySize64（均包含运行时提交，单位 MB）。

.PARAMETER AppDir
    Release 输出目录，默认 ..\Shortpad\bin\Release\net10.0-windows10.0.17763.0。

.PARAMETER ShowTrials
    首次呼出之后额外重复测量的呼出次数。

.PARAMETER SettingsTrials
    首次打开设置窗口之后额外重复测量的开关次数。

.PARAMETER IdleSeconds
    隐藏主窗口后的静置秒数。

.PARAMETER WarmupSeconds
    空闲采样前等待后台启动活动结束的预热秒数，默认 20。

.PARAMETER OutputJson
    可选，把完整结果写入 JSON 文件。

.PARAMETER KeepTemp
    保留临时应用副本、数据目录与日志（默认测量结束后删除）。
#>
[CmdletBinding()]
param(
    [string]$AppDir,
    [ValidateRange(0, 1000)]
    [int]$ShowTrials = 20,
    [ValidateRange(0, 1000)]
    [int]$SettingsTrials = 10,
    [ValidateRange(1, 3600)]
    [int]$IdleSeconds = 30,
    [ValidateRange(0, 600)]
    [int]$WarmupSeconds = 20,
    [string]$OutputJson,
    [switch]$KeepTemp
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT') { throw '此脚本仅支持 Windows。' }

$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $AppDir) {
    $AppDir = Join-Path $scriptDir '..\Shortpad\bin\Release\net10.0-windows10.0.17763.0'
}

$resolvedAppDir = (Resolve-Path -LiteralPath $AppDir).Path
$exePath = Join-Path $resolvedAppDir 'Shortpad.exe'
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "找不到 $exePath。请先执行 Release 构建：msbuild Shortpad.sln /p:Configuration=Release。"
}

$existing = @(Get-Process -Name 'Shortpad' -ErrorAction SilentlyContinue)
if ($existing.Count -gt 0) {
    $ids = ($existing | ForEach-Object { $_.Id }) -join ', '
    throw "检测到正在运行的 Shortpad 进程（PID: $ids）。请先退出所有 Shortpad 实例，避免单实例互斥与输入干扰。"
}

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$nativeSource = @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class ShortpadPerfNative
{
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int maxCount);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr hObj, int index, StringBuilder info, uint length, out uint needed);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    const byte VK_CONTROL = 0x11;
    const uint KEYEVENTF_KEYUP = 0x0002;

    public static void MakeDpiAware() { SetThreadDpiAwarenessContext(new IntPtr(-4)); }

    public static bool IsWorkstationLocked()
    {
        IntPtr desktop = OpenInputDesktop(0, false, 0x0001);
        if (desktop == IntPtr.Zero) return true;
        try
        {
            var name = new StringBuilder(256);
            uint needed;
            if (!GetUserObjectInformation(desktop, 2, name, (uint)(name.Capacity * 2), out needed)) return true;
            if (!string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase)) return true;
        }
        finally { CloseDesktop(desktop); }

        // Windows 10/11 的锁屏界面运行在 Default 桌面上，需再检查前台窗口。
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return true;
        uint processId;
        GetWindowThreadProcessId(foreground, out processId);
        try
        {
            using (var process = Process.GetProcessById((int)processId))
            {
                if (string.Equals(process.ProcessName, "LockApp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(process.ProcessName, "LogonUI", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }

        var title = new StringBuilder(256);
        GetWindowText(foreground, title, title.Capacity);
        var text = title.ToString();
        return text.IndexOf("锁屏界面", StringComparison.Ordinal) >= 0
            || text.IndexOf("Lock Screen", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool IsShownCore(IntPtr mainHwnd)
    {
        RECT rect;
        if (mainHwnd == IntPtr.Zero || !GetWindowRect(mainHwnd, out rect)) return false;
        var center = new POINT { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 };
        return WindowFromPoint(center) == mainHwnd;
    }

    public static bool IsShown(IntPtr mainHwnd)
    {
        MakeDpiAware();
        return IsShownCore(mainHwnd);
    }

    public static IntPtr FindMainWindow(uint pid)
    {
        MakeDpiAware();
        IntPtr best = IntPtr.Zero;
        int bestArea = 0;
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            uint windowPid;
            GetWindowThreadProcessId(hwnd, out windowPid);
            if (windowPid != pid || !IsWindowVisible(hwnd)) return true;

            var className = new StringBuilder(256);
            GetClassName(hwnd, className, className.Capacity);
            if (!className.ToString().StartsWith("HwndWrapper[Shortpad", StringComparison.Ordinal)) return true;

            RECT rect;
            if (!GetWindowRect(hwnd, out rect)) return true;
            int area = (rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            if (area > bestArea) { best = hwnd; bestArea = area; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    static void TapControl()
    {
        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        Thread.Sleep(10);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    static void TapControlDown()
    {
        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
    }

    static void TapControlUp()
    {
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static double MeasureShowLatency(IntPtr mainHwnd, int timeoutMs)
    {
        MakeDpiAware();
        if (IsShownCore(mainHwnd)) throw new InvalidOperationException("测量呼出前主窗口已经显示");
        TapControlDown();
        Thread.Sleep(10);
        var sw = Stopwatch.StartNew();
        TapControlUp();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (IsShownCore(mainHwnd)) return sw.Elapsed.TotalMilliseconds;
            Thread.SpinWait(50);
        }
        return -1;
    }

    public static double MeasureHideLatency(IntPtr mainHwnd, int timeoutMs)
    {
        MakeDpiAware();
        if (!IsShownCore(mainHwnd)) throw new InvalidOperationException("测量隐藏前主窗口未显示");
        TapControlDown();
        Thread.Sleep(10);
        var sw = Stopwatch.StartNew();
        TapControlUp();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (!IsShownCore(mainHwnd)) return sw.Elapsed.TotalMilliseconds;
            Thread.SpinWait(50);
        }
        return -1;
    }

    public static bool TapAndWaitShown(IntPtr mainHwnd, int timeoutMs)
    {
        MakeDpiAware();
        if (!IsShownCore(mainHwnd)) TapControl();
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (IsShownCore(mainHwnd)) return true;
            Thread.SpinWait(100);
        }
        return false;
    }

    public static bool TapAndWaitHidden(IntPtr mainHwnd, int timeoutMs)
    {
        MakeDpiAware();
        if (IsShownCore(mainHwnd)) TapControl();
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (!IsShownCore(mainHwnd)) return true;
            Thread.SpinWait(100);
        }
        return false;
    }

    public static IntPtr FindWindowByTitle(uint pid, string title)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            uint windowPid;
            GetWindowThreadProcessId(hwnd, out windowPid);
            if (windowPid != pid || !IsWindowVisible(hwnd)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(hwnd, sb, sb.Capacity);
            if (sb.ToString() == title) { found = hwnd; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static double CloseWindowAndWaitGone(IntPtr hwnd, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        if (!PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero)) return -1;
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (!IsWindowVisible(hwnd)) return sw.Elapsed.TotalMilliseconds;
            Thread.SpinWait(50);
        }
        return -1;
    }

    public static uint GetWindowDpi(IntPtr hwnd) { return GetDpiForWindow(hwnd); }
    public static int GetScreenWidth() { MakeDpiAware(); return GetSystemMetrics(0); }
    public static int GetScreenHeight() { MakeDpiAware(); return GetSystemMetrics(1); }
}
'@
Add-Type -TypeDefinition $nativeSource -Language CSharp

if ([ShortpadPerfNative]::IsWorkstationLocked()) {
    throw '检测到锁屏或安全桌面。PERF-02 依赖真实的 Ctrl 按键与 UI Automation，请解锁后再运行。'
}

function Get-Stats {
    param([double[]]$Values)

    $values = @($Values | Where-Object { $_ -ge 0 })
    if ($values.Count -eq 0) { return $null }
    $sorted = @($values | Sort-Object)
    $n = $sorted.Count
    $median = if (($n % 2) -eq 1) {
        $sorted[($n - 1) / 2]
    } else {
        ($sorted[($n / 2) - 1] + $sorted[$n / 2]) / 2.0
    }
    $p95Index = [Math]::Min($n - 1, [Math]::Max(0, [int][Math]::Ceiling(0.95 * $n) - 1))
    $mean = ($values | Measure-Object -Average).Average

    [pscustomobject][ordered]@{
        count  = $n
        minMs  = [Math]::Round(($values | Measure-Object -Minimum).Minimum, 3)
        meanMs = [Math]::Round($mean, 3)
        medianMs = [Math]::Round($median, 3)
        p95Ms  = [Math]::Round($sorted[$p95Index], 3)
        maxMs  = [Math]::Round(($values | Measure-Object -Maximum).Maximum, 3)
    }
}

function Get-ProcessSnapshot {
    param([System.Diagnostics.Process]$Process)

    $Process.Refresh()
    [pscustomobject][ordered]@{
        workingSetMB     = [Math]::Round($Process.WorkingSet64 / 1MB, 2)
        privateMemoryMB  = [Math]::Round($Process.PrivateMemorySize64 / 1MB, 2)
        peakWorkingSetMB = [Math]::Round($Process.PeakWorkingSet64 / 1MB, 2)
        threadCount      = $Process.Threads.Count
        handleCount      = $Process.HandleCount
        cpuTotalMs       = [Math]::Round($Process.TotalProcessorTime.TotalMilliseconds, 2)
    }
}

function Get-SettingsButton {
    param([IntPtr]$MainHwnd)

    $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($MainHwnd)
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    $buttons = $mainElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    foreach ($button in $buttons) {
        try {
            if ($button.Current.HelpText -eq '打开设置窗口') { return $button }
        } catch { }
    }
    throw '未找到设置按钮（UIA HelpText=“打开设置窗口”）。请确认界面未改动。'
}

function Measure-SettingsOpen {
    param([IntPtr]$MainHwnd, [uint32]$TargetProcessId, [string]$Title, [int]$TimeoutMs)

    $button = Get-SettingsButton -MainHwnd $MainHwnd
    $invoke = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $invoke.Invoke()
    $settingsHwnd = [IntPtr]::Zero
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $settingsHwnd = [ShortpadPerfNative]::FindWindowByTitle($TargetProcessId, $Title)
        if ($settingsHwnd -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 2
    }
    $elapsed = $sw.Elapsed.TotalMilliseconds
    if ($settingsHwnd -eq [IntPtr]::Zero) {
        throw "设置窗口在 $TimeoutMs ms 内未出现。"
    }
    [pscustomobject]@{ latencyMs = $elapsed; hwnd = $settingsHwnd }
}

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ("shortpad-perf-" + [Guid]::NewGuid().ToString('N'))
$appCopy = Join-Path $tempRoot 'app'
$dataDir = Join-Path $tempRoot 'data'
$stdoutLog = Join-Path $tempRoot 'stdout.log'
$stderrLog = Join-Path $tempRoot 'stderr.log'
$appProcess = $null
$mainHwnd = [IntPtr]::Zero
$logPath = Join-Path $dataDir 'logs\Shortpad.log'

$proxyNames = @('no_proxy', 'http_proxy', 'https_proxy', 'all_proxy')
$savedProxy = @{}
foreach ($name in $proxyNames) {
    $savedProxy[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    if ($null -ne $savedProxy[$name]) {
        # Start-Process 在环境同时存在大小写重复的代理变量时会抛 ArgumentException
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
}

try {
    New-Item -ItemType Directory -Path $appCopy -Force | Out-Null
    Get-ChildItem -LiteralPath $resolvedAppDir -Force | Copy-Item -Destination $appCopy -Recurse -Force
    Remove-Item -LiteralPath (Join-Path $appCopy 'settings.ini') -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $appCopy 'logs') -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    [IO.File]::WriteAllText(
        (Join-Path $appCopy 'settings.ini'),
        "path=$dataDir`r`n",
        [Text.UTF8Encoding]::new($false))

    $startupTimeoutMs = 30000
    $startupWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $appProcess = Start-Process -FilePath (Join-Path $appCopy 'Shortpad.exe') `
        -WorkingDirectory $appCopy -PassThru `
        -RedirectStandardOutput $stdoutLog -RedirectStandardError $stderrLog

    $windowCreatedMs = -1.0
    $readyMs = -1.0
    while ($startupWatch.ElapsedMilliseconds -lt $startupTimeoutMs) {
        if ($appProcess.HasExited) {
            throw "Shortpad 启动后提前退出（退出码 $($appProcess.ExitCode)）。"
        }
        if ($mainHwnd -eq [IntPtr]::Zero) {
            $candidate = [ShortpadPerfNative]::FindMainWindow([uint32]$appProcess.Id)
            if ($candidate -ne [IntPtr]::Zero) {
                $mainHwnd = $candidate
                $windowCreatedMs = $startupWatch.Elapsed.TotalMilliseconds
            }
        }
        if ($readyMs -lt 0 -and (Test-Path -LiteralPath $logPath)) {
            try {
                $logText = [IO.File]::ReadAllText($logPath, [Text.Encoding]::UTF8)
                if ($logText.Contains('启动初始化完成')) {
                    $readyMs = $startupWatch.Elapsed.TotalMilliseconds
                }
            } catch { }
        }
        if ($mainHwnd -ne [IntPtr]::Zero -and $readyMs -ge 0) { break }
        Start-Sleep -Milliseconds 5
    }
    if ($mainHwnd -eq [IntPtr]::Zero -or $readyMs -lt 0) {
        throw "Shortpad 在 $startupTimeoutMs ms 内未完成启动（mainHwnd=$mainHwnd, readyMs=$readyMs）。"
    }

    $appPid = [uint32]$appProcess.Id
    $settleMs = 300
    $settleWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $startupHiddenMs = -1.0
    $settleTimeoutMs = 10000
    while ($settleWatch.ElapsedMilliseconds -lt $settleTimeoutMs) {
        $shown = [ShortpadPerfNative]::IsShown($mainHwnd)
        if (-not $shown -and $settleWatch.ElapsedMilliseconds -ge $settleMs) {
            $startupHiddenMs = $startupWatch.Elapsed.TotalMilliseconds
            break
        }
        Start-Sleep -Milliseconds 25
    }
    if ($startupHiddenMs -lt 0) {
        throw '启动后主窗口持续处于显示状态；请检查是否已有其他 Shortpad 实例或开始验收时状态异常。'
    }

    $envInfo = [ordered]@{}
    try {
        $os = Get-CimInstance Win32_OperatingSystem
        $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
        $computer = Get-CimInstance Win32_ComputerSystem
        $envInfo = [ordered]@{
            osCaption      = [string]$os.Caption
            osVersion      = [string]$os.Version
            osBuild        = [string]$os.BuildNumber
            cpuName        = ([string]$cpu.Name).Trim()
            cpuCores       = [int]$cpu.NumberOfCores
            cpuLogical     = [int]$cpu.NumberOfLogicalProcessors
            cpuMaxClockMHz = [int]$cpu.MaxClockSpeed
            totalMemoryGB  = [Math]::Round([double]$computer.TotalPhysicalMemory / 1GB, 2)
            screenWidth    = [ShortpadPerfNative]::GetScreenWidth()
            screenHeight   = [ShortpadPerfNative]::GetScreenHeight()
        }
    } catch {
        $envInfo = [ordered]@{ error = $_.Exception.Message }
    }
    $envInfo.dpiScale = [Math]::Round([ShortpadPerfNative]::GetWindowDpi($mainHwnd) / 96.0, 3)
    $envInfo.powerShell = $PSVersionTable.PSVersion.ToString()
    $envInfo.appFileVersion = (Get-Item -LiteralPath (Join-Path $appCopy 'Shortpad.exe')).VersionInfo.FileVersion
    $runtimeConfigPath = Join-Path $appCopy 'Shortpad.runtimeconfig.json'
    if (Test-Path -LiteralPath $runtimeConfigPath) {
        try {
            $runtimeConfig = Get-Content -LiteralPath $runtimeConfigPath -Raw -Encoding utf8 | ConvertFrom-Json
            $envInfo.dotnetFramework = [string]$runtimeConfig.runtimeOptions.framework.version
            $envInfo.dotnetTfm = [string]$runtimeConfig.runtimeOptions.tfm
        } catch { }
    }

    $result = [ordered]@{
        generatedAt = (Get-Date).ToString('o')
        appDir      = $resolvedAppDir
        parameters  = [ordered]@{
            showTrials     = $ShowTrials
            settingsTrials = $SettingsTrials
            idleSeconds    = $IdleSeconds
            idleWarmupSeconds = $WarmupSeconds
            settleMs       = $settleMs
        }
        method      = [ordered]@{
            coldStart  = 'Start-Process -> log contains 启动初始化完成; 主窗口创建时间与预创建隐藏完成时间同时记录'
            show       = 'release Ctrl (key down held 10ms then up) -> WindowFromPoint on main window center == main window'
            settings   = 'UIA Invoke on HelpText=打开设置窗口 -> window title visible; WM_CLOSE -> IsWindowVisible false'
            idle       = 'hidden main window, WarmupSeconds warmup, then TotalProcessorTime delta over elapsed wall time'
            memory     = 'Process.WorkingSet64 / PrivateMemorySize64 / PeakWorkingSet64'
            statistics = 'nearest-rank p95; first measurement reported separately'
            polling    = 'watchdog busy SpinWait; timeout checks via Stopwatch'
            inputNote  = 'measurement sends global Ctrl key events; run unattended and keep foreground not fullscreen/blacklisted'
        }
        environment = $envInfo
        startup     = [ordered]@{
            windowCreatedMs = [Math]::Round($windowCreatedMs, 3)
            readyMs         = [Math]::Round($readyMs, 3)
            prewarmHiddenMs = [Math]::Round($startupHiddenMs, 3)
            settleMs        = $settleMs
        }
    }

    $memoryAfterStartup = Get-ProcessSnapshot -Process $appProcess

    $timeoutMs = 5000
    $firstShowMs = [ShortpadPerfNative]::MeasureShowLatency($mainHwnd, $timeoutMs)
    if ($firstShowMs -lt 0) { throw '首次 Ctrl 呼出超时。请确认前台不是全屏程序，且 Shortpad 未被禁用。' }
    Start-Sleep -Milliseconds 200
    $firstHideMs = [ShortpadPerfNative]::MeasureHideLatency($mainHwnd, $timeoutMs)
    if ($firstHideMs -lt 0) { throw '首次隐藏超时。' }
    Start-Sleep -Milliseconds 100

    $showMs = [System.Collections.Generic.List[double]]::new()
    $hideMs = [System.Collections.Generic.List[double]]::new()
    for ($i = 0; $i -lt $ShowTrials; $i++) {
        $showValue = [ShortpadPerfNative]::MeasureShowLatency($mainHwnd, $timeoutMs)
        if ($showValue -lt 0) { throw "第 $($i + 1) 次重复呼出超时。" }
        $showMs.Add($showValue)
        Start-Sleep -Milliseconds 200
        $hideValue = [ShortpadPerfNative]::MeasureHideLatency($mainHwnd, $timeoutMs)
        if ($hideValue -lt 0) { throw "第 $($i + 1) 次重复隐藏超时。" }
        $hideMs.Add($hideValue)
        Start-Sleep -Milliseconds 100
    }
    $memoryAfterShowCycles = Get-ProcessSnapshot -Process $appProcess

    if (-not [ShortpadPerfNative]::TapAndWaitShown($mainHwnd, $timeoutMs)) {
        throw '为设置窗口测试呼出主窗口失败。'
    }
    Start-Sleep -Milliseconds 200
    $settingsTitle = 'Shortpad设置'
    $firstOpen = Measure-SettingsOpen -MainHwnd $mainHwnd -TargetProcessId $appPid -Title $settingsTitle -TimeoutMs $timeoutMs
    Start-Sleep -Milliseconds 150
    $firstCloseMs = [ShortpadPerfNative]::CloseWindowAndWaitGone($firstOpen.hwnd, $timeoutMs)
    if ($firstCloseMs -lt 0) { throw '首次关闭设置窗口超时。' }
    Start-Sleep -Milliseconds 250

    $settingsOpenMs = [System.Collections.Generic.List[double]]::new()
    $settingsCloseMs = [System.Collections.Generic.List[double]]::new()
    for ($i = 0; $i -lt $SettingsTrials; $i++) {
        $opened = Measure-SettingsOpen -MainHwnd $mainHwnd -TargetProcessId $appPid -Title $settingsTitle -TimeoutMs $timeoutMs
        $settingsOpenMs.Add($opened.latencyMs)
        Start-Sleep -Milliseconds 150
        $closeValue = [ShortpadPerfNative]::CloseWindowAndWaitGone($opened.hwnd, $timeoutMs)
        if ($closeValue -lt 0) { throw "第 $($i + 1) 次关闭设置窗口超时。" }
        $settingsCloseMs.Add($closeValue)
        Start-Sleep -Milliseconds 250
    }
    $memoryAfterSettingsCycles = Get-ProcessSnapshot -Process $appProcess

    if (-not [ShortpadPerfNative]::TapAndWaitHidden($mainHwnd, $timeoutMs)) {
        throw '进入空闲测量前隐藏主窗口失败。'
    }
    if ($WarmupSeconds -gt 0) {
        Start-Sleep -Milliseconds ($WarmupSeconds * 1000)
    }
    $idleCpuStart = (Get-ProcessSnapshot -Process $appProcess).cpuTotalMs
    $idleWatch = [System.Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Milliseconds ($IdleSeconds * 1000)
    $idleElapsedMs = $idleWatch.Elapsed.TotalMilliseconds
    $idleSnapshot = Get-ProcessSnapshot -Process $appProcess
    $idleCpuDelta = [Math]::Max(0.0, $idleSnapshot.cpuTotalMs - $idleCpuStart)

    $result.memory = [ordered]@{
        afterStartup        = $memoryAfterStartup
        afterShowCycles     = $memoryAfterShowCycles
        afterSettingsCycles = $memoryAfterSettingsCycles
        afterIdle           = $idleSnapshot
    }
    $result.show = [ordered]@{
        firstMs         = [Math]::Round($firstShowMs, 3)
        firstHideMs     = [Math]::Round($firstHideMs, 3)
        repeated        = Get-Stats -Values $showMs.ToArray()
        repeatedHide    = Get-Stats -Values $hideMs.ToArray()
        hideRepeatedMs  = $hideMs.ToArray()
        repeatedValues  = $showMs.ToArray()
    }
    $result.settings = [ordered]@{
        firstOpenMs    = [Math]::Round($firstOpen.latencyMs, 3)
        firstCloseMs   = [Math]::Round($firstCloseMs, 3)
        repeatedOpen   = Get-Stats -Values $settingsOpenMs.ToArray()
        repeatedClose  = Get-Stats -Values $settingsCloseMs.ToArray()
        openValuesMs   = $settingsOpenMs.ToArray()
        closeValuesMs  = $settingsCloseMs.ToArray()
    }
    $result.idle = [ordered]@{
        requestedSeconds     = $IdleSeconds
        warmupSeconds        = $WarmupSeconds
        elapsedSeconds       = [Math]::Round($idleElapsedMs / 1000.0, 3)
        cpuDeltaMs           = [Math]::Round($idleCpuDelta, 3)
        cpuPercentOneCore    = if ($idleElapsedMs -gt 0) { [Math]::Round($idleCpuDelta / $idleElapsedMs * 100.0, 3) } else { 0 }
    }
    $result.process = [ordered]@{
        pid = $appProcess.Id
        processStartTime = $appProcess.StartTime.ToString('o')
    }

    if ($OutputJson) {
        $jsonPath = [IO.Path]::GetFullPath($OutputJson)
        $jsonDir = Split-Path -Parent $jsonPath
        if ($jsonDir) { New-Item -ItemType Directory -Path $jsonDir -Force | Out-Null }
        $json = $result | ConvertTo-Json -Depth 12
        [IO.File]::WriteAllText($jsonPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    }

    Write-Host ''
    Write-Host '=== Shortpad 性能基线 ==='
    Write-Host ("环境: {0}; {1}; {2} 物理核 / {3} 逻辑核; {4} GB RAM; {5}x{6} @ {7}x" -f `
        $envInfo.osCaption, $envInfo.cpuName, $envInfo.cpuCores, $envInfo.cpuLogical, `
        $envInfo.totalMemoryGB, $envInfo.screenWidth, $envInfo.screenHeight, $envInfo.dpiScale)
    Write-Host ("冷启动: 主窗口 {0} ms, 启动初始化完成 {1} ms, 预创建隐藏完成 {2} ms" -f `
        $result.startup.windowCreatedMs, $result.startup.readyMs, $result.startup.prewarmHiddenMs)
    Write-Host ("首次呼出: {0} ms; 首次隐藏: {1} ms" -f $result.show.firstMs, $result.show.firstHideMs)
    if ($result.show.repeated) {
        $s = $result.show.repeated
        Write-Host ("重复呼出 ({0} 次): min {1} / mean {2} / median {3} / p95 {4} / max {5} ms" -f `
            $s.count, $s.minMs, $s.meanMs, $s.medianMs, $s.p95Ms, $s.maxMs)
    }
    Write-Host ("首次设置窗口: 打开 {0} ms, 关闭 {1} ms" -f $result.settings.firstOpenMs, $result.settings.firstCloseMs)
    if ($result.settings.repeatedOpen) {
        $o = $result.settings.repeatedOpen
        $c = $result.settings.repeatedClose
        Write-Host ("重复打开设置窗口 ({0} 次): median {1} / p95 {2} ms; 关闭: median {3} / p95 {4} ms" -f `
            $o.count, $o.medianMs, $o.p95Ms, $c.medianMs, $c.p95Ms)
    }
    Write-Host ("空闲（预热 {0} 秒后）{1} 秒: CPU {2} ms ({3}% 单核), 工作集 {4} MB, 私有内存 {5} MB, 线程 {6}, 句柄 {7}" -f `
        $result.idle.warmupSeconds, $result.idle.elapsedSeconds, $result.idle.cpuDeltaMs, $result.idle.cpuPercentOneCore, `
        $idleSnapshot.workingSetMB, $idleSnapshot.privateMemoryMB, $idleSnapshot.threadCount, $idleSnapshot.handleCount)
    Write-Host ("空闲前（设置窗口循环后）: 工作集 {0} MB, 私有内存 {1} MB, 线程 {2}, 句柄 {3}" -f `
        $memoryAfterSettingsCycles.workingSetMB, $memoryAfterSettingsCycles.privateMemoryMB, `
        $memoryAfterSettingsCycles.threadCount, $memoryAfterSettingsCycles.handleCount)
    if ($OutputJson) { Write-Host "JSON 已写入: $jsonPath" }
    Write-Host ''
}
catch {
    if (Test-Path -LiteralPath $logPath) {
        Write-Host '--- Shortpad 日志尾部 ---' -ForegroundColor Yellow
        Get-Content -LiteralPath $logPath -Encoding utf8 -Tail 30 | ForEach-Object { Write-Host $_ }
    }
    throw
}
finally {
    if ($appProcess -and -not $appProcess.HasExited) {
        try {
            Stop-Process -Id $appProcess.Id -Force -ErrorAction Stop
            $appProcess.WaitForExit(5000) | Out-Null
        } catch { }
    }
    if ($appProcess) { $appProcess.Dispose() }
    foreach ($name in $proxyNames) {
        if ($null -ne $savedProxy[$name]) {
            [Environment]::SetEnvironmentVariable($name, $savedProxy[$name], 'Process')
        }
    }
    if ($KeepTemp) {
        Write-Host "临时目录已保留: $tempRoot"
    } elseif (Test-Path -LiteralPath $tempRoot) {
        try { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction Stop } catch { }
    }
}
