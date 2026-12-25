namespace Shortpad.Contracts.Mcp;

public sealed record McpSearchItem(string ActionId, string Name, string Type, bool Executable);
public sealed record McpCommandResult(string Status, string Code, string Message);

public interface IMcpSearchSession
{
    IReadOnlyList<McpSearchItem> Search(string query, int limit = 8);
    Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken);
}
