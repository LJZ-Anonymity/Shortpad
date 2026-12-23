using System.Text;

namespace Shortpad.Helpers.Common
{
    /// <summary>
    /// “作为命令运行”的命令行拆分：文件路径可用双引号包裹空格，参数保持原始引号。
    /// </summary>
    public static class CommandLineHelper
    {
        /// <summary>
        /// 拆分可执行文件路径与参数。支持引号包裹的可执行文件路径（含空格），
        /// 参数部分原样保留（包括其中的引号与空格）。
        /// </summary>
        public static (string FileName, string Arguments) SplitCommand(string? command)
        {
            string text = (command ?? string.Empty).Trim();
            if (text.Length == 0)
                return (string.Empty, string.Empty);

            var buffer = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < text.Length; i++)
            {
                char current = text[i];
                if (current == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (char.IsWhiteSpace(current) && !inQuotes)
                {
                    string fileName = buffer.ToString();
                    string arguments = text.Substring(i + 1).TrimStart();
                    return (fileName, arguments);
                }
                else
                {
                    buffer.Append(current);
                }
            }

            return (buffer.ToString(), string.Empty);
        }
    }
}
