using Shortpad.Contracts.Launching;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Shortpad.Mcp.Tools
{
    [McpServerToolType]
    public sealed class ShortpadTools(IActionLauncher launcher)
    {
        [McpServerTool(Name = "shortpad_run_action")]
        [Description("通过 Shortpad 运行动作")]
        public async Task<string> RunAction(
            [Description("文件或文件夹的路径，多个路径使用分号分隔")] string paths,
            CancellationToken cancellationToken = default)
        {
            return "true";
        }
    }
}