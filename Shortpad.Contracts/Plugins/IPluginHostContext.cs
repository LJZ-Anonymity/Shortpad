using Shortpad.Contracts.Models;

namespace Shortpad.Contracts.Plugins
{
    /// <summary>
    /// 宿主注入给插件的服务对象，取代旧的 PluginHostBridge 静态钩子。
    /// 生命周期与插件激活一致；每个插件实例拿到的是绑定到自身 Id 的独立 context。
    /// </summary>
    public interface IPluginHostContext
    {
        /// <summary>与 IPluginModule.Id 一致</summary>
        string PluginId { get; }

        /// <summary>插件数据目录（AppDataRoot\ExtensionData\&lt;Id&gt;），已创建</summary>
        string DataDirectory { get; }

        /// <summary>宿主 API 版本，便于扩展做向后兼容判断</summary>
        int HostApiVersion { get; }

        /// <summary>弹 toast（内部走宿主事件通道）</summary>
        void ShowToast(string message, ToastType type);
    }
}