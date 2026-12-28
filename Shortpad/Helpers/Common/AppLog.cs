using System.IO;

namespace Shortpad.Helpers.Common
{
    /// <summary>
    /// 主程序日志。写入程序目录下的 logs，按大小轮转。
    /// 只记录诊断所需上下文，不记录访问令牌或动作参数。
    /// </summary>
    public static class AppLog
    {
        private const long MaxFileSizeBytes = 5 * 1024 * 1024;
        private const int MaxArchivedFiles = 3;

        private static readonly object _lock = new();

        internal static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "logs");
        internal static string CurrentFilePath => Path.Combine(DirectoryPath, "Shortpad.log");

        public static void Init()
        {
            try
            {
                lock (_lock)
                {
                    EnsureLogFileLocked();
                }
            }
            catch
            {
                // 日志不可用不应影响程序运行
            }
        }

        public static void Info(string message) => Write("INFO", message);

        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string message) => Write("ERROR", message);

        /// <summary>记录异常，保留类型与堆栈便于定位</summary>
        public static void Error(string context, Exception ex)
            => Write("ERROR", $"{context}: {ex.GetType().Name}: {ex.Message}\n{Describe(ex)}");

        /// <summary>
        /// 展开异常链。XAML 解析失败的真实原因通常在 InnerException 里。
        /// </summary>
        private static string Describe(Exception ex)
        {
            var builder = new System.Text.StringBuilder();
            int depth = 0;
            for (var current = ex; current != null && depth < 5; current = current.InnerException, depth++)
            {
                builder.Append($"--- {current.GetType().Name}: {current.Message}\n{current.StackTrace}\n");
            }
            return builder.ToString();
        }

        private static void Write(string level, string message)
        {

            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}\n";
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(line);

            try
            {
                lock (_lock)
                {
                    string logFile = EnsureLogFileLocked();
                    long currentSize = 0;
                    try { currentSize = new FileInfo(logFile).Length; } catch { }

                    if (currentSize + bytes.Length > MaxFileSizeBytes) RotateLocked(logFile);

                    using var fs = new FileStream(logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    fs.Write(bytes, 0, bytes.Length);
                }
            }
            catch
            {
                // 写入失败时静默处理，避免日志问题引发二次异常
            }
        }

        private static string EnsureLogFileLocked()
        {
            string dir = DirectoryPath;
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "Shortpad.log");
        }

        private static void RotateLocked(string logFile)
        {
            try
            {
                string oldest = ArchivePath(logFile, MaxArchivedFiles);
                if (File.Exists(oldest)) File.Delete(oldest);

                for (int i = MaxArchivedFiles - 1; i >= 1; i--)
                {
                    string from = ArchivePath(logFile, i);
                    string to = ArchivePath(logFile, i + 1);
                    if (File.Exists(from)) File.Move(from, to, overwrite: true);
                }

                if (File.Exists(logFile)) File.Move(logFile, ArchivePath(logFile, 1), overwrite: true);
            }
            catch
            {
                // 轮转失败时继续写当前文件
            }
        }

        private static string ArchivePath(string logFile, int index) => $"{logFile}.{index}";
    }
}
