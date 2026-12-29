using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Shortpad.Services.Actions;

namespace Shortpad.Windows.ToolWindows;

public partial class SequenceProgressWindow : Window
{
    private readonly CancellationTokenSource cancellation;
    private bool pluginExecution;

    internal SequenceProgressWindow(string title, CancellationTokenSource cancellation)
    {
        InitializeComponent();
        this.cancellation = cancellation;
        SequenceTitle.Text = title;
        SourceInitialized += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            const int index = -20, noActivate = 0x08000000;
            if (IntPtr.Size == 8) SetWindowLongPtr(hwnd, index, GetWindowLongPtr(hwnd, index) | (nint)noActivate);
            else SetWindowLong(hwnd, index, GetWindowLong(hwnd, index) | noActivate);
        };
        SizeChanged += (_, _) =>
        {
            Rect area = SystemParameters.WorkArea;
            Left = Math.Max(area.Left, area.Right - ActualWidth - 16);
            Top = Math.Max(area.Top, area.Bottom - ActualHeight - 16);
        };
    }

    internal void Update(SequenceStepUpdate update)
    {
        if (update.State == SequenceStepState.Started)
            CurrentStep.Text = $"步骤 {update.Number} · {update.Title}";
        else if (update.State == SequenceStepState.Dispatched)
            LastStep.Text = $"已触发 · {update.Title}";
        else
        {
            CurrentStep.Text = $"步骤 {update.Number} · {update.Title}";
            LastStep.Text = update.Reason;
        }
    }

    internal void ConfigurePluginExecution(bool supportsCancel)
    {
        pluginExecution = true;
        CurrentStep.Text = "正在执行插件动作…";
        LastStep.Text = supportsCancel ? "取消需等待插件确认。" : "此动作不支持取消。";
        CancelButton.Content = "请求取消";
        CancelButton.Visibility = supportsCancel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        cancellation.Cancel();
        if (pluginExecution)
        {
            CancelButton.IsEnabled = false;
            LastStep.Text = "已请求取消，等待插件最终结果。";
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint hwnd, int index, int value);
}
