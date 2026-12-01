using Shortpad.Contracts.Models;

namespace Shortpad.Contracts.Extensions
{
    /// <summary>
    /// 宿主注入给扩展的服务对象，取代旧的 ExtensionHostBridge 静态钩子。
    /// 生命周期与扩展激活一致；每个扩展实例拿到的是绑定到自身 Id 的独立 context。
    /// </summary>
    public interface IExtensionHostContext
    {
        /// <summary>与 IExtensionModule.Id 一致</summary>
        string ExtensionId { get; }

        /// <summary>扩展数据目录（AppDataRoot\ExtensionData\&lt;Id&gt;），已创建</summary>
        string DataDirectory { get; }

        /// <summary>宿主 API 版本，便于扩展做向后兼容判断</summary>
        int HostApiVersion { get; }

        /// <summary>弹 toast（内部走宿主事件通道）</summary>
        void ShowToast(string message, ToastType type);
    }
}