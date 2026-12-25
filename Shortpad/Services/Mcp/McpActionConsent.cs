using Shortpad.Contracts.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace Shortpad.Services.Mcp;

internal static class McpActionConsent
{
    // Location in the panel and usage counters may change without changing the action.
    internal static string Fingerprint(ButtonData data) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            data.Title, data.Location, data.Data1, data.Data2, data.Data3, data.ActionType
        })));

    internal static bool IsSupported(ActionType type) => type is ActionType.OpenFile or ActionType.OpenWebsite
        or ActionType.OpenFiles or ActionType.OpenUwpApp or ActionType.OpenUri;
}

public sealed record McpConsentItem(string Uid, string Fingerprint, string Name, ActionType Type, bool Granted);
