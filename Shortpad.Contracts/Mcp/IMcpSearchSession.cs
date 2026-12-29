using System.Text.Json.Serialization;

namespace Shortpad.Contracts.Mcp;

public sealed record McpSearchItem(string ActionId, string Name, string Type, bool Executable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);
public sealed record McpCommandResult(string Status, string Code, string Message);

public interface IMcpSearchSession
{
    IReadOnlyList<McpSearchItem> Search(string query, int limit = 8);
    Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken);
}

public interface IMcpCancellableSearchSession
{
    Task<IReadOnlyList<McpSearchItem>> SearchAsync(string query, int limit, CancellationToken cancellationToken);
}
