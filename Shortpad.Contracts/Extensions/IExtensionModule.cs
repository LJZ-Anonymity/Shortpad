using System;
using System.Threading.Tasks;

namespace Shortpad.Contracts.Extensions
{
    public interface IExtensionModule
    {
        /// <summary>
        /// 稳定标识（反向域名，如 com.shortpad.ext.hello）。用于数据目录、去重。
        /// </summary>
        string Id { get; }

        /// <summary>
        /// 扩展名称
        /// </summary>
        string Name { get; }

        /// <summary>
        /// 扩展版本
        /// </summary>
        Version Version { get; }

        /// <summary>
        /// 作者
        /// </summary>
        string Author { get; }

        /// <summary>
        /// 扩展描述
        /// </summary>
        string Description { get; }

        /// <summary>
        /// 扩展图标数据
        /// </summary>
        byte[] IconData { get; }

        /// <summary>
        /// 是否有面板菜单
        /// </summary>
        bool HasContextMenu { get; }

        /// <summary>
        /// 最低宿主 API 版本；HostProtocol.Version &lt; 此值时拒绝激活
        /// </summary>
        int MinHostApiVersion { get; }

        Task ActivateAsync(IExtensionHostContext context);
        Task DeactivateAsync();
    }
}