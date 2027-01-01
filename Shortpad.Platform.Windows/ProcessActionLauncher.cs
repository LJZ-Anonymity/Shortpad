using System.Runtime.InteropServices;
using Shortpad.Contracts.Launching;
using File = System.IO.File;
using System.Diagnostics;
using Microsoft.Win32;
using System.IO;

namespace Shortpad.Platform.Windows.Launching
{
    /// <summary>
    /// 执行“启动程序/打开文件/打开网址”动作的统一入口。
    /// 优先走 Windows Shell 以保留管理员权限、工作目录和窗口状态等语义。
    /// </summary>
    public sealed class ProcessActionLauncher : IActionLauncher
    {
        private readonly string _tempDataFolder;

        public ProcessActionLauncher(string tempDataFolder)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tempDataFolder);
            _tempDataFolder = tempDataFolder;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern nint FindWindow(string? className, string windowName);
        [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint window, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);

        private static bool TryActivateExistingWindow(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return false;
            nint window = FindWindow(null, title);
            if (window == 0) return false;
            if (IsIconic(window)) ShowWindowAsync(window, 9);
            return SetForegroundWindow(window);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr ShellExecute(
            IntPtr hwnd, string lpOperation, string lpFile,
            string? lpParameters, string? lpDirectory, int nShowCmd);

        /// <summary>在工作线程中按启动类型分派，异常统一转换为失败结果。</summary>
        public Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    return request.Kind switch
                    {
                        LaunchKind.OpenFile => OpenFile(request),
                        LaunchKind.OpenWebsite => OpenWebsite(request),
                        LaunchKind.OpenUri => OpenUri(request),
                        LaunchKind.OpenUwpApp => OpenUwpApp(request),
                        _ => LaunchResult.Fail($"未知的启动类型：{request.Kind}")
                    };
                }
                catch (Exception ex)
                {
                    return LaunchResult.Fail(ex.Message);
                }
            }, ct);
        }

        private LaunchResult OpenFile(LaunchRequest req)
        {
            Directory.CreateDirectory(_tempDataFolder);
            string actualFileName = req.Location;
            if (!req.LiteralLocation) ParseCommandLine(req.Location, out actualFileName, out _);

            // 可选的“激活已打开窗口”仅在标题匹配时生效，失败后仍继续正常启动。
            if (req.TryActivateExistingWindow)
            {
                string windowTitle = Path.GetFileNameWithoutExtension(actualFileName);
                if (TryActivateExistingWindow(windowTitle)) return LaunchResult.Ok();
            }

            string ext = Path.GetExtension(actualFileName);
            if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
            {
                return ProcessShortcutFile(req);
            }

            string? dir = Path.GetDirectoryName(actualFileName);
            RunShellCommand(req.Location, req, dir ?? _tempDataFolder);
            return LaunchResult.Ok();
        }

        private LaunchResult ProcessShortcutFile(LaunchRequest req)
        {
            // 交给系统解析快捷方式，保留其参数和“起始位置”。
            RunShellCommand(req.Location, req);
            return LaunchResult.Ok();
        }

        private LaunchResult OpenWebsite(LaunchRequest req)
        {
            string website = req.Location;
            // 模式编号与设置界面的下拉选项一一对应，8 为“自定义浏览器”。
            switch (req.WebsiteMode)
            {
                case 0: LaunchDefaultBrowser(website); break;
                case 1: LaunchInternetExplorer(website); break;
                case 2: LaunchMicrosoftEdge(website); break;
                case 3: LaunchEdgeAppMode(website); break;
                case 4: LaunchEdgeInPrivateMode(website); break;
                case 5: LaunchChrome(website); break;
                case 6: LaunchChromeAppMode(website); break;
                case 7: LaunchChromeIncognitoMode(website); break;
                case 8: return LaunchCustomBrowser(website, req.BrowserPath);
                default: return LaunchResult.Fail($"未知的网站打开方式：{req.WebsiteMode}");
            }
            return LaunchResult.Ok();
        }

        private LaunchResult OpenUri(LaunchRequest req)
        {
            string? command = req.Location?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(command))
            {
                RunShellCommand(command, req);
            }
            return LaunchResult.Ok();
        }

        private LaunchResult OpenUwpApp(LaunchRequest req)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"shell:AppsFolder\\{req.Location}",
                UseShellExecute = true
            });
            return LaunchResult.Ok();
        }

        private void RunShellCommand(string fileName, LaunchRequest req, string? workingDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return;

            string actualFileName = fileName;
            string? arguments = null;
            if (!req.LiteralLocation) ParseCommandLine(fileName, out actualFileName, out arguments);
            arguments = req.Arguments ?? arguments;
            workingDirectory = string.IsNullOrWhiteSpace(req.WorkingDirectory) ? workingDirectory : req.WorkingDirectory;
            string operation = req.RunAsAdmin ? "runas" : "open";
            int nShowCmd = req.WindowStyle switch
            {
                WindowShowStyle.Minimized => 7,
                WindowShowStyle.Maximized => 3,
                _ => 1
            };

            IntPtr result = ShellExecute(IntPtr.Zero, operation, actualFileName, arguments, workingDirectory, nShowCmd);

            // ShellExecute 返回值不大于 32 表示调用失败，退回 Process.Start 再尝试一次。
            if ((int)result <= 32)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = actualFileName,
                    Arguments = arguments ?? string.Empty,
                    Verb = operation,
                    UseShellExecute = true,
                    WindowStyle = req.WindowStyle switch
                    {
                        WindowShowStyle.Minimized => ProcessWindowStyle.Minimized,
                        WindowShowStyle.Maximized => ProcessWindowStyle.Maximized,
                        _ => ProcessWindowStyle.Normal
                    }
                };
                if (!string.IsNullOrWhiteSpace(workingDirectory)) psi.WorkingDirectory = workingDirectory;
                Process.Start(psi);
            }
        }

        private static void ParseCommandLine(string commandLine, out string fileName, out string? arguments)
        {
            // 支持带引号的路径、直接存在的文件/目录、带空格的 .exe 路径以及“程序 参数”形式。
            fileName = commandLine;
            arguments = null;
            if (string.IsNullOrWhiteSpace(commandLine)) return;
            commandLine = commandLine.Trim();

            if (commandLine.StartsWith("\""))
            {
                int endQuote = commandLine.IndexOf('"', 1);
                if (endQuote > 0)
                {
                    fileName = commandLine.Substring(1, endQuote - 1);
                    if (commandLine.Length > endQuote + 1) arguments = commandLine.Substring(endQuote + 1).Trim();
                    return;
                }
            }

            if (File.Exists(commandLine) || Directory.Exists(commandLine))
            {
                fileName = commandLine;
                return;
            }

            int exeIndex = commandLine.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex > 0)
            {
                int split = exeIndex + 4;
                if (commandLine.Length > split && commandLine[split] == ' ')
                {
                    fileName = commandLine.Substring(0, split);
                    arguments = commandLine.Substring(split + 1).Trim();
                    return;
                }
            }

            int spaceIndex = commandLine.IndexOf(' ');
            if (spaceIndex > 0)
            {
                fileName = commandLine.Substring(0, spaceIndex);
                arguments = commandLine.Substring(spaceIndex + 1).Trim();
            }
        }

        private void LaunchDefaultBrowser(string website) => Process.Start(new ProcessStartInfo { FileName = website, UseShellExecute = true });

        private void LaunchInternetExplorer(string website)
        {
            string iePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Internet Explorer\iexplore.exe");
            if (File.Exists(iePath)) Process.Start(new ProcessStartInfo { FileName = iePath, Arguments = website, UseShellExecute = true });
            else LaunchDefaultBrowser(website);
        }

        private void LaunchMicrosoftEdge(string website) => Process.Start("microsoft-edge:" + website);

        private void LaunchEdgeAppMode(string website) => Process.Start(new ProcessStartInfo { FileName = GetEdgeBrowserPath(), Arguments = $"--app={website}", UseShellExecute = true });

        private void LaunchEdgeInPrivateMode(string website) => Process.Start(new ProcessStartInfo { FileName = GetEdgeBrowserPath(), Arguments = $"--inprivate {website}", UseShellExecute = true });

        private void LaunchChrome(string website) => Process.Start(new ProcessStartInfo { FileName = GetChromeBrowserPath(), Arguments = website, UseShellExecute = true });

        private void LaunchChromeAppMode(string website) => Process.Start(new ProcessStartInfo { FileName = GetChromeBrowserPath(), Arguments = $"--app={website}", UseShellExecute = true });

        private void LaunchChromeIncognitoMode(string website) => Process.Start(new ProcessStartInfo { FileName = GetChromeBrowserPath(), Arguments = $"-incognito {website}", UseShellExecute = true });

        private LaunchResult LaunchCustomBrowser(string website, string? browserPath)
        {
            if (string.IsNullOrWhiteSpace(website) || string.IsNullOrWhiteSpace(browserPath))
                return LaunchResult.Fail("网址或自定义浏览器路径为空。");
            if (!File.Exists(browserPath)) return LaunchResult.Fail($"指定的浏览器不存在：{browserPath}");

            Process.Start(new ProcessStartInfo { FileName = browserPath, Arguments = website, UseShellExecute = true });
            return LaunchResult.Ok();
        }

        private static string GetEdgeBrowserPath()
        {
            // 先查 App Paths 注册表，其次检查常见安装目录，最后交给 PATH 查找。
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe");
                if (key?.GetValue("") is string fromReg && File.Exists(fromReg)) return fromReg;
            }
            catch { }

            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
            };
            foreach (var p in candidates) if (File.Exists(p)) return p;
            return "msedge.exe";
        }

        private static string GetChromeBrowserPath()
        {
            // Chrome 可能安装在系统目录或用户目录，逐项检查后再回退到 PATH。
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe");
                if (key?.GetValue("") is string fromReg && File.Exists(fromReg)) return fromReg;
            }
            catch { }

            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe"),
            };
            foreach (var p in candidates) if (File.Exists(p)) return p;
            return "chrome.exe";
        }
    }
}
