using System.Runtime.InteropServices;
using Shortpad.Windows.MainWindows;
using System.Windows.Interop;
using System.Diagnostics;
using Shortpad.Managers;
using System.Windows;
using System.Text;

namespace Shortpad.Helpers.Platform
{
    public static class WindowHelper
    {
        #region 一些Dll函数
        // 设置窗口位置和大小
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint); // 获取鼠标位置

        // 设置窗口位置和大小
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags); // 设置窗口位置和大小

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X; // 鼠标X坐标
            public int Y; // 鼠标Y坐标
        }

        // 窗口置顶相关常量
        private const int HWND_TOPMOST = -1; // 置顶
        private const int HWND_NOTOPMOST = -2;
        private const int SWP_NOSIZE = 0x0001; // 不调整大小
        private const int SWP_NOMOVE = 0x0002; // 不调整位置
        private const int SWP_NOZORDER = 0x0004; // 不调整Z轴顺序
        private const int SWP_NOACTIVATE = 0x0010;

        // 查找窗口句柄
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern nint FindWindow(string lpClassName, string lpWindowName); // 查找窗口句柄

        // 设置前台窗口
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(nint hWnd); // 设置前台窗口

        [DllImport("user32.dll")]
        private static extern bool IsIconic(nint hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(nint hWnd, int command);

        // 获取当前活动窗口句柄
        [DllImport("user32.dll")]
        private static extern nint GetForegroundWindow(); // 当前活动窗口句柄

        // 获取窗口进程ID
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId); // 窗口进程ID

        // 判断窗口是否最大化
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsZoomed(nint hWnd); // 窗口最大化

        // 获取窗口样式
        [DllImport("user32.dll")]
        public static extern uint GetWindowLong(nint hWnd, int nIndex); // 窗口样式

        // 获取系统参数
        [DllImport("user32.dll")]
        public static extern uint GetSystemMetrics(int nIndex); // 屏幕宽度

        // 判断是否全屏
        [DllImport("user32.dll")]
        public static extern bool GetClientRect(nint hWnd, out RECT rect); // 窗口客户区矩形

        [DllImport("user32.dll")]
        private static extern nint GetParent(nint hWnd); // 获取父窗口句柄

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(nint hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int left; // 窗口左边缘
            public int top;  // 窗口上边缘
            public int right; // 窗口右边缘
            public int bottom; // 窗口下边缘
        }

        // 窗口样式常量
        private const uint WS_CAPTION = 0x00C00000; // 标题栏
        private const uint WS_POPUP = 0x80000000; // 弹出窗口
        private const int GWL_STYLE = -20; // 窗口样式
        private const int SM_CXSCREEN = 0; // 屏幕宽度
        private const int SM_CYSCREEN = 1; // 屏幕高度

        // 获取鼠标下的窗口句柄
        [DllImport("user32.dll")]
        private static extern nint WindowFromPoint(System.Drawing.Point point);

        // 获取窗口类名
        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        private const uint GA_ROOT = 2;

        #endregion

        /// <summary>
        /// 将窗口置顶
        /// </summary>
        /// <param name="window"> 窗口对象 </param>
        public static void SetWindowTopmost(Window window)
        {
            nint hWnd = new WindowInteropHelper(window).Handle; // 获取窗口句柄
            SetWindowPos(hWnd, new nint(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE); // 设置窗口置顶
        }

        // 恢复前台顺序，同时不使所有者窗口永久置顶。
        internal static void ActivateRestoredWindow(Window window)
        {
            if (!window.IsVisible) return;
            nint handle = new WindowInteropHelper(window).Handle;
            if (handle == 0) return;
            if (window.Activate() && GetForegroundWindow() == handle) return;
            if (SetForegroundWindow(handle) && GetForegroundWindow() == handle) return;

            const uint flags = SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE;
            if (!window.Topmost)
            {
                SetWindowPos(handle, new nint(HWND_TOPMOST), 0, 0, 0, 0, flags);
                SetWindowPos(handle, new nint(HWND_NOTOPMOST), 0, 0, 0, 0, flags);
            }
            window.Activate();
            SetForegroundWindow(handle);
        }

        /// <summary>
        /// 尝试打开已经存在的窗口
        /// </summary>
        /// <param name="windowTitle"> 窗口标题 </param>
        /// <param name="windowHandle"> 窗口句柄 </param>
        public static bool TryToOpenExitingWindow(string? windowTitle, nint windowHandle = default)
        {
            if (windowHandle == 0 && !string.IsNullOrWhiteSpace(windowTitle))
                windowHandle = FindWindow(null, windowTitle);
            if (windowHandle == 0) return false;
            if (IsIconic(windowHandle)) ShowWindowAsync(windowHandle, 9);
            return SetForegroundWindow(windowHandle);
        }

        /// <summary>
        /// 获取当前活动窗口句柄
        /// </summary>
        public static nint GetCurrentForegroundWindow() => GetForegroundWindow();

        /// <summary>
        /// 获取窗口进程ID
        /// </summary>
        /// <param name="hWnd"> 窗口句柄 </param>
        public static uint GetWindowProcessId(nint hWnd)
        {
            GetWindowThreadProcessId(hWnd, out uint processId); // 获取窗口进程ID
            return processId; // 返回窗口进程ID
        }

        /// <summary>
        /// 打开目标窗口
        /// </summary>
        /// <param name="targetWindow"> 窗口对象 </param>
        public static void OpenTargetWindow(string targetWindow, string sceneType = null)
        {
            Window window = null;

            try
            {
                foreach (Window w in Application.Current.Windows)
                {
                    if (targetWindow == "SettingWindow" && w is SettingWindow sw)
                    {
                        window = sw;
                        break;
                    }
                    else if (targetWindow == "ActionPageManageWindow" && w is ActionPageManageWindow apmw)
                    {
                        window = apmw;
                        if (!string.IsNullOrEmpty(sceneType))
                        {
                            apmw.TypeChanged(sceneType);
                        }
                        break;
                    }
                }
            }
            catch { }

            if (window != null)
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                nint windowHandle = new WindowInteropHelper(window).Handle;
                TryToOpenExitingWindow(null, windowHandle);
            }
            else
            {
                window = CreateWindow(targetWindow, sceneType);
                if (window != null)
                    window.Show();
            }

            if (!AppStateManager.MainWindowPinned)
                AppStateManager.MainWindowInstance?.HideWindowSilently();
        }

        private static Window CreateWindow(string windowType, string sceneType = null)
        {
            switch (windowType)
            {
                case "SettingWindow":
                    return new SettingWindow();
                case "ActionPageManageWindow":
                    return string.IsNullOrEmpty(sceneType)
                        ? new ActionPageManageWindow()
                        : new ActionPageManageWindow(sceneType);
                default:
                    return null;
            }
        }

        /// <summary>
        /// 判断是否全屏
        /// </summary>
        public static bool IsFullScreen()
        {
            nint hWnd = GetForegroundWindow();
            uint style = GetWindowLong(hWnd, GWL_STYLE);
            int screenWidth = (int)GetSystemMetrics(SM_CXSCREEN);
            int screenHeight = (int)GetSystemMetrics(SM_CYSCREEN);
            if (!GetClientRect(hWnd, out RECT rect)) return false;
            int windowWidth = rect.right - rect.left;
            int windowHeight = rect.bottom - rect.top;
            return ((style & WS_POPUP) == WS_POPUP && (style & WS_CAPTION) != WS_CAPTION)
                || (windowWidth == screenWidth && windowHeight == screenHeight) || IsZoomed(hWnd);
        }

        /// <summary>
        /// 获取焦点窗口的进程名称
        /// </summary>
        public static string GetProcessName()
        {
            nint foregroundWindow = GetCurrentForegroundWindow(); // 获取当前活动窗口句柄
            uint processId = GetWindowProcessId(foregroundWindow); // 获取窗口进程ID
            using Process process = Process.GetProcessById((int)processId); // 获取进程对象
            return process.ProcessName; // 返回进程名称
        }

        // 设置主窗口焦点
        public static void SetMainWindowFocused()
        {
            MainWindow mainWindow = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(); // 获取主窗口对象
            if (mainWindow != null) // 主窗口对象不为空
                mainWindow.Activate(); // 激活主窗口
        }

        // 延时关闭窗口
        public static async Task CloseMenuAsync(Window window)
        {
            await Task.Delay(1000); // 延迟100毫秒
            window.Close(); // 关闭窗口
        }

        /// <summary>
        /// 获取鼠标位置并设置窗口位置
        /// </summary>
        /// <param name="window"> 要定位的窗口 </param>
        /// <param name="left"> 窗口左边界 </param>
        /// <param name="top"> 窗口上边界 </param>
        private static void SetWindowPosition(Window window, int left, int top)
        {
            nint hWnd = new WindowInteropHelper(window).Handle; // 获取窗口句柄
            SetWindowPos(hWnd, nint.Zero, left, top, 0, 0, SWP_NOSIZE | SWP_NOZORDER); // 设置窗口位置
        }

        /// <summary>
        /// 将窗口定位到鼠标位置附近
        /// </summary>
        /// <param name="window"> 要定位的窗口 </param>
        public static void SetWindowPositionNearMouse(Window window)
        {
            GetCursorPos(out POINT cursorPos); // 获取鼠标位置
            SetWindowPosition(window, cursorPos.X, cursorPos.Y); // 设置窗口位置
        }

        /// <summary>
        /// 将窗口左下角定位到鼠标位置附近
        /// </summary>
        /// <param name="window"> 要定位的窗口 </param>
        public static void SetWindowBottomLeftNearMouse(Window window)
        {
            GetCursorPos(out POINT cursorPos); // 获取鼠标位置

            // 计算窗口左下角的位置
            int left = cursorPos.X - 20; // 窗口左边界
            int top = cursorPos.Y - 290; // 窗口上边界（鼠标Y坐标减去窗口高度）

            SetWindowPosition(window, left, top); // 设置窗口位置
        }

        /// <summary>
        /// 将窗口中心定位到鼠标位置（若窗口真实可见区域会超出鼠标所在屏幕工作区，则自动推回屏幕内）
        /// </summary>
        public static void SetWindowCenterAtMouse(Window window,
            double? centerOffsetYFromTop = null,
            FrameworkElement visibleElement = null)
        {
            if (!GetCursorPos(out POINT cursorPos)) return;

            // 首次 Show 前 ActualWidth/Height=0，回退到 XAML 里的 Width/Height
            double w = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
            double h = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
            if (double.IsNaN(w) || w <= 0) w = 450;
            if (double.IsNaN(h) || h <= 0) h = 850;

            // 参考点：默认窗口中心；否则用调用方给的"距顶距离"
            double anchorX = w / 2.0;
            double anchorY = centerOffsetYFromTop ?? h / 2.0;

            // 物理像素 → DIP（未显示时 PresentationSource 为 null，按 100% 处理）
            double scaleX = 1.0, scaleY = 1.0;
            var src = PresentationSource.FromVisual(window);
            if (src?.CompositionTarget != null)
            {
                scaleX = src.CompositionTarget.TransformFromDevice.M11;
                scaleY = src.CompositionTarget.TransformFromDevice.M22;
            }

            // 鼠标物理像素 → DIP
            double mouseDipX = cursorPos.X * scaleX;
            double mouseDipY = cursorPos.Y * scaleY;

            double left = mouseDipX - anchorX;
            double top = mouseDipY - anchorY;

            // 边界约束：优先基于真实可见区域（ViewBorder），排除透明边距/阴影
            if (TryGetVisibleAreaRect(visibleElement, window,
                out double vLeft, out double vTop, out double vWidth, out double vHeight))
            {
                // 可见区域在目标位置下的屏幕矩形（DIP）
                double targetVLeft = left + vLeft;
                double targetVTop = top + vTop;

                (double clampedVLeft, double clampedVTop) = ClampToScreenWorkArea(
                    targetVLeft, targetVTop, vWidth, vHeight, scaleX, scaleY,
                    cursorPos.X, cursorPos.Y);

                // 把可见区域的位移量反推回窗口位置
                left += clampedVLeft - targetVLeft;
                top += clampedVTop - targetVTop;
            }
            else
            {
                // 可见区域未就绪（首次 Show 前/未加载），回退到窗口尺寸约束
                (left, top) = ClampToScreenWorkArea(
                    left, top, w, h, scaleX, scaleY, cursorPos.X, cursorPos.Y);
            }

            // 直接设 Left/Top（DIP），Show 时会应用
            window.Left = left;
            window.Top = top;
        }

        /// <summary>
        /// 将窗口位置约束到鼠标所在屏幕的工作区内（不包含任务栏，不包含阴影）。
        /// 当窗口尺寸大于工作区时，优先贴靠工作区左上角。
        /// </summary>
        /// <param name="scaleX"> 物理像素 → DIP 的 X 缩放系数 </param>
        /// <param name="scaleY"> 物理像素 → DIP 的 Y 缩放系数 </param>
        private static (double Left, double Top) ClampToScreenWorkArea(
            double left, double top, double width, double height,
            double scaleX, double scaleY, int mouseScreenX, int mouseScreenY)
        {
            try
            {
                var screen = System.Windows.Forms.Screen.FromPoint(
                    new System.Drawing.Point(mouseScreenX, mouseScreenY));
                var wa = screen.WorkingArea; // 物理像素（已排除任务栏）

                // 工作区物理像素 → DIP（使用与 left/top 相同的缩放系数，保证自洽）
                double waLeft = wa.Left * scaleX;
                double waTop = wa.Top * scaleY;
                double waRight = (wa.Left + wa.Width) * scaleX;
                double waBottom = (wa.Top + wa.Height) * scaleY;

                // 先约束右/下边界，再约束左/上边界：
                // 当窗口比工作区还大时，优先贴靠左上角，避免"左约束"与"右约束"互相覆盖导致抖动。
                if (left + width > waRight) left = waRight - width;
                if (top + height > waBottom) top = waBottom - height;

                if (left < waLeft) left = waLeft;
                if (top < waTop) top = waTop;
            }
            catch { } // 屏幕查询失败就保持原值

            return (left, top);
        }

        /// <summary>
        /// 尝试获取可见区域相对窗口左上角的 DIP 矩形（偏移 + 尺寸）
        /// </summary>
        private static bool TryGetVisibleAreaRect(
            FrameworkElement visibleElement, Window window,
            out double left, out double top, out double width, out double height)
        {
            left = top = width = height = 0;

            if (visibleElement == null || !visibleElement.IsLoaded) return false;
            if (visibleElement.ActualWidth <= 0 || visibleElement.ActualHeight <= 0) return false;

            try
            {
                Point offset = visibleElement.TranslatePoint(new Point(0, 0), window);
                if (double.IsNaN(offset.X) || double.IsNaN(offset.Y)) return false;

                left = offset.X;
                top = offset.Y;
                width = visibleElement.ActualWidth;
                height = visibleElement.ActualHeight;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 获取窗口 DPI 缩放系数（1.0 = 96 DPI）
        /// </summary>
        private static double GetWindowDpiScale(nint hWnd)
        {
            try
            {
                uint dpi = GetDpiForWindow(hWnd);
                if (dpi > 0) return dpi / 96.0;
            }
            catch { }
            return 1.0;
        }

        /// <summary>
        /// 获取窗口矩形并转换为 WPF 的 DIP 坐标（支持高 DPI、最大化窗口、多屏）
        /// </summary>
        public static bool TryGetWindowRectInDips(nint hWnd,
            out double left, out double top, out double width, out double height)
        {
            left = top = width = height = 0;
            if (hWnd == nint.Zero) return false;

            RECT rect;
            bool ok;
            // 最大化窗口：GetWindowRect 会包含屏幕外的边框阴影，用 DWM 扩展边框修正
            if (IsZoomed(hWnd) &&
                DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect,
                    Marshal.SizeOf<RECT>()) == 0)
            {
                ok = true;
            }
            else
            {
                ok = GetWindowRect(hWnd, out rect);
            }
            if (!ok) return false;

            double scale = GetWindowDpiScale(hWnd);
            left = rect.left / scale;
            top = rect.top / scale;
            width = (rect.right - rect.left) / scale;
            height = (rect.bottom - rect.top) / scale;
            return true;
        }

        /// <summary>
        /// 将窗口居中到当前前台窗口（按 DIP 对齐，夹取到前台窗口所在屏幕的工作区）
        /// </summary>
        public static bool CenterWindowOnForeground(Window window)
        {
            nint fg = GetCurrentForegroundWindow();
            if (fg == nint.Zero) return false;

            // 排除自身，避免"居中到自己的旧位置"
            nint self = new WindowInteropHelper(window).EnsureHandle();
            if (fg == self) return false;

            if (!TryGetWindowRectInDips(fg,
                out double fgLeft, out double fgTop, out double fgWidth, out double fgHeight))
                return false;

            // 未布局前 ActualWidth 为 0，回退到 Width；两者都无效则放弃
            double w = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
            double h = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
            if (double.IsNaN(w) || w <= 0) return false;
            if (double.IsNaN(h) || h <= 0) return false;

            double left = fgLeft + (fgWidth - w) / 2;
            double top = fgTop + (fgHeight - h) / 2;

            // 夹取到前台窗口所在屏幕的工作区（DIP）
            try
            {
                var screen = System.Windows.Forms.Screen.FromHandle(fg);
                var wa = screen.WorkingArea;
                double scale = GetWindowDpiScale(fg);
                double waLeft = wa.Left / scale;
                double waTop = wa.Top / scale;
                double waWidth = wa.Width / scale;
                double waHeight = wa.Height / scale;

                left = Math.Max(waLeft, Math.Min(left, waLeft + waWidth - w));
                top = Math.Max(waTop, Math.Min(top, waTop + waHeight - h));
            }
            catch { } // 屏幕查询失败就保持居中值

            window.Left = left;
            window.Top = top;
            return true;
        }

        /// <summary>
        /// 判断鼠标是否在任务栏上
        /// </summary>
        public static bool IsMouseOnTaskbar()
        {
            try
            {
                GetCursorPos(out POINT cursorPos); // 获取鼠标位置
                // 使用WindowFromPoint获取鼠标下的窗口句柄
                nint windowHandle = WindowFromPoint(new System.Drawing.Point(cursorPos.X, cursorPos.Y));
                if (windowHandle == nint.Zero) return false;

                // 获取窗口类名
                StringBuilder className = new StringBuilder(256);
                GetClassName(windowHandle, className, className.Capacity);
                string classNameStr = className.ToString().ToLower();

                // 检查是否是任务栏窗口类
                return classNameStr.Contains("shell_traywnd") || 
                       classNameStr.Contains("shell_secondarytraywnd") ||
                       classNameStr.Contains("taskbar");
            }
            catch
            {
                // 如果API调用失败，回退到坐标比较方法
                GetCursorPos(out POINT cursorPos);
                Rect workArea = SystemParameters.WorkArea;
                return cursorPos.Y >= workArea.Height;
            }
        }

        /// <summary>
        /// 判断鼠标是否在桌面上
        /// </summary>
        public static bool IsMouseOnDesktop()
        {
            try
            {
                GetCursorPos(out POINT cursorPos);
                nint hWnd = WindowFromPoint(new System.Drawing.Point(cursorPos.X, cursorPos.Y));
                if (hWnd == nint.Zero) return false;

                // 桌面图标窗口可能挂在 WorkerW / Progman 下面，需要沿父窗口链向上找
                nint current = hWnd;
                for (int depth = 0; depth < 8 && current != nint.Zero; depth++)
                {
                    StringBuilder className = new StringBuilder(256);
                    GetClassName(current, className, className.Capacity);
                    string cls = className.ToString().ToLowerInvariant();

                    if (cls == "progman" || cls == "workerw")
                        return true;

                    if (cls == "shell_traywnd" || cls == "shell_secondarytraywnd")
                        return false; // 鼠标在任务栏上，不算桌面

                    current = GetParent(current);
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 鼠标位置下的顶层窗口
        /// </summary>
        public static IntPtr GetMousePointWindow()
        {
            if (!GetCursorPos(out var pt)) return IntPtr.Zero;
            IntPtr hwnd = WindowFromPoint(pt);
            return hwnd == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hwnd, GA_ROOT);
        }

        /// <summary>
        /// 是否为任务栏/桌面/Shortpad 自己这类"无意义"的窗口
        /// </summary>
        public static bool IsIrrelevantWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return true;

            var sb = new StringBuilder(256);
            if (GetClassName(hwnd, sb, sb.Capacity) > 0)
            {
                string cls = sb.ToString();
                if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                         or "Progman" or "WorkerW" or "NotifyIconOverflowWindow")
                    return true;
            }

            try
            {
                uint pid = WindowHelper.GetWindowProcessId(hwnd);
                using var p = Process.GetProcessById((int)pid);
                if (string.Equals(p.ProcessName, "Shortpad", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }

            return false;
        }
    }
}
