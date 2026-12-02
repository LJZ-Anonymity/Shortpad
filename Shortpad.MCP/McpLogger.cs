using System.Text;

namespace Shortpad.Mcp
{
    internal static class McpLogger
    {
        private static readonly Lock _gate = new();

        private static readonly string LogDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Shortpad", "logs");

        private static readonly string LogPath = Path.Combine(LogDir, "mcp.log");

        public static void Info(string message) => Write("INFO", message, null);

        public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

        private static void Write(string level, string message, Exception? ex)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                  .Append(" [").Append(level).Append("] ")
                  .AppendLine(message);

                if (ex != null)
                    sb.AppendLine(ex.ToString());

                lock (_gate)
                {
                    Directory.CreateDirectory(LogDir);
                    File.AppendAllText(LogPath, sb.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
                // 日志写入失败不能影响主流程
            }
        }
    }
}