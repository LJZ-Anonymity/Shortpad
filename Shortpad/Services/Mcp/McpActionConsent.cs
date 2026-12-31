using Shortpad.Contracts.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace Shortpad.Services.Mcp;

internal static class McpActionConsent
{
    // 面板中的位置和使用次数可以改变，不改变动作本身。
    internal static string Fingerprint(ButtonData data) => Fingerprint(data,
        data.ActionType == ActionType.LoadPlugin ? McpPluginVerification.Describe(data) : null);

    internal static string Fingerprint(ButtonData data, McpVerifiedPlugin? plugin)
    {
        string action = Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            data.Title, data.Location, data.Data1, data.Data2, data.Data3, data.ActionType
        })));
        if (data.ActionType != ActionType.LoadPlugin) return action;
        if (plugin is null) return "";
        string bound = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { action, data.ActionUid, data.Description })));
        return $"plugin|{plugin.Id}|{plugin.Hash}|{bound}";
    }

    internal static bool IsSupported(ActionType type) => type is ActionType.OpenFile or ActionType.OpenWebsite
        or ActionType.OpenUwpApp or ActionType.OpenUri or ActionType.LoadPlugin or ActionType.ActionSequence;
}

public sealed record McpConsentItem(string Uid, string Fingerprint, string Name, ActionType Type, bool Granted, string Status);
