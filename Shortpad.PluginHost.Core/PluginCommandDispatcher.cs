using System.Text.Json;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

// 调用方负责在插件所需的调度线程执行，并串行处理业务命令。
public sealed class PluginCommandDispatcher(
    IPluginModule ext, IPluginHostContext context, PluginLifecycle lifecycle, Action<string>? log = null)
{
    public async Task<HostResult> ExecuteAsync(HostEnvelope envelope, PluginActionControl? control = null)
    {
        try
        {
            switch (envelope.Type)
            {
                case "handshake":
                    return HandleHandshake(envelope.Payload);

                case "metadata":
                    return GetMetadata(ext);

                case "settings-get":
                    if (ext is not IPluginSettings settings)
                        return new(false, "插件不支持设置。");
                    await lifecycle.EnsureInitializedAsync();
                    return new(true) { Settings = PluginSettingsValidation.Validate(settings.GetSettings()) };

                case "settings-save":
                    if (ext is not IPluginSettings saver || envelope.Payload is not { ValueKind: JsonValueKind.Object })
                        return new(false, "插件设置请求无效。");
                    await lifecycle.EnsureInitializedAsync();
                    var properties = envelope.Payload.Value.EnumerateObject().ToArray();
                    if (properties.Length > 32 || properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
                        return new(false, "插件设置字段重复或过多。");
                    var values = envelope.Payload.Value.Deserialize<Dictionary<string, string>>();
                    PluginSettingsValidation.ValidateValues(saver.GetSettings(), values);
                    await saver.SaveSettingsAsync(values!);
                    return new(true);

                case "menu-items":
                    if (ext.HasContextMenu && ext is IPluginContextMenu)
                        await lifecycle.EnsureInitializedAsync();
                    return GetMenuItems(ext);

                case "menu-invoke":
                    if (ext.HasContextMenu && ext is IPluginContextMenu)
                        await lifecycle.EnsureInitializedAsync();
                    return await InvokeMenuItemAsync(ext, envelope.Payload);

                case "activate":
                    await lifecycle.EnsureInitializedAsync();
                    lifecycle.MarkUsed();
                    await ext.ActivateAsync(context).ConfigureAwait(true);
                    return new HostResult(true);

                case "plugin-action":
                    if (ext is IPluginActions && envelope.Payload is not null)
                        await lifecycle.EnsureInitializedAsync();
                    return await InvokePluginActionAsync(ext, envelope.Payload, control);

                case "deactivate":
                    await lifecycle.StopAsync(force: true);
                    return new HostResult(true);

                case "shutdown":
                    await lifecycle.StopAsync();
                    return new HostResult(true);

                default:
                    return new HostResult(false,
                        $"Unknown action: {envelope.Type}",
                        HostProtocol.ErrorUnknownCommand);
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"[命令执行异常] Type={envelope.Type}: {ex}");
            return new HostResult(false, envelope.Type == "plugin-action" ? "插件动作执行失败。" : ex.ToString(), HostProtocol.ErrorUnknownCommand);
        }
    }

    private static async Task<HostResult> InvokePluginActionAsync(IPluginModule ext, JsonElement? payload, PluginActionControl? control)
    {
        if (ext is not IPluginActions actions || payload is null)
            return new(false, "插件不支持此动作。");
        var request = payload.Value.Deserialize<PluginActionInvocation>();
        if (request is null)
            return new(false, "插件动作参数无效。");
        var outcome = await PluginActionDispatcher.ExecuteAsync(actions, request, control?.Token ?? default, control is null ? null : control.SetCancelable);
        return new(outcome.Completion == PluginActionCompletion.Completed,
            outcome.Completion == PluginActionCompletion.Failed ? outcome.Message ?? "插件动作未完成。" : null)
        { ActionOutcome = outcome };
    }

    private static HostResult GetMenuItems(IPluginModule ext)
    {
        if (!ext.HasContextMenu || ext is not IPluginContextMenu menu)
            return new(false, "插件不支持契约菜单。", HostProtocol.ErrorMenuUnsupported);
        var items = menu.GetMenuItems();
        if (items is null || items.Count > 100 || items.Any(i => i is null ||
                string.IsNullOrWhiteSpace(i.Id) || i.Id.Length > 128 ||
                string.IsNullOrWhiteSpace(i.Label) || i.Label.Length > 256) ||
            items.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() != items.Count)
            return new(false, "插件菜单格式无效。", HostProtocol.ErrorInvalidMenu);
        return new(true) { MenuItems = items.ToArray() };
    }

    private static async Task<HostResult> InvokeMenuItemAsync(IPluginModule ext, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.String })
            return new(false, "缺少菜单项标识。", HostProtocol.ErrorInvalidMenu);
        string? id = payload.Value.GetString();
        var result = GetMenuItems(ext);
        if (!result.Ok) return result;
        if (!result.MenuItems!.Any(i => i.Id == id && i.Enabled))
            return new(false, "菜单项不存在或已禁用。", HostProtocol.ErrorInvalidMenu);
        await ((IPluginContextMenu)ext).InvokeMenuItemAsync(id!);
        return new(true);
    }

    private HostResult HandleHandshake(JsonElement? payload)
    {
        HandshakeRequest? req;
        try { req = payload?.Deserialize<HandshakeRequest>(); }
        catch (JsonException ex)
        {
            return new HostResult(false,
                $"handshake payload 无效: {ex.Message}",
                HostProtocol.ErrorInvalidEnvelope);
        }

        if (req is null)
            return new HostResult(false, "缺少 handshake payload", HostProtocol.ErrorInvalidEnvelope);

        log?.Invoke($"收到握手请求: clientVersion={req.ClientVersion}, hostVersion={HostProtocol.Version}");

        if (req.ClientVersion != HostProtocol.Version)
        {
            string detail = $"协议版本不匹配：客户端 {req.ClientVersion}，宿主 {HostProtocol.Version}";
            log?.Invoke($"[握手失败] {detail}");
            return new HostResult(false, detail, HostProtocol.ErrorVersionMismatch);
        }

        return new HostResult(true);
    }

    private HostResult GetMetadata(IPluginModule ext)
    {
        try
        {
            // 版本在宿主侧转换为字符串后再传输
            string version = ext.Version?.ToString() ?? "0.0";

            var meta = new ModuleMetadata(
                Id: ext.Id ?? string.Empty,
                Name: ext.Name ?? string.Empty,
                Version: version,
                Author: ext.Author ?? string.Empty,
                Description: ext.Description ?? string.Empty,
                HasContextMenu: ext.HasContextMenu,
                Icon: ext.IconData,
                MinHostApiVersion: ext.MinHostApiVersion)
            {
                Actions = ext is IPluginActions actions ? PluginActionDispatcher.ValidateForPlugin(actions) : null,
                HasSettings = ext is IPluginSettings
            };

            return new HostResult(true, null, null, meta);
        }
        catch (Exception ex)
        {
            log?.Invoke($"[元数据读取失败] {ex}");
            return new HostResult(false, ex.ToString(), HostProtocol.ErrorUnknownCommand);
        }
    }
}
