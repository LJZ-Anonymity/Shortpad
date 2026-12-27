using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;
using Shortpad.Database.Core;
using Shortpad.Managers;
using Shortpad.Helpers.Platform;
using Shortpad.UI.Media;

namespace Shortpad.Plugins.Marketplace;

internal static class PluginActionAdder
{
    internal static async Task<string> AddAsync(MarketEntry entry, string table, int slot)
    {
        if (!IsValidSlot(table, slot)) return "目标面板或槽位已变更。";
        var db = new ButtonDatabase();
        if (db.GetButtonDataByID(slot, table) is not null) return "目标槽位已有动作。";
        string? path = MarketInstaller.FindInstalled(entry.Plugin.Id);
        if (path is null)
        {
            await MarketInstaller.InstallAsync(entry, CancellationToken.None);
            path = MarketInstaller.FindInstalled(entry.Plugin.Id);
        }
        if (path is null || !File.Exists(path)) return "未找到已安装的插件。";
        if (!PluginAvailabilityStore.Current.IsEnabled(path)) return "插件已禁用，请先在插件管理中启用。";
        var manifest = PluginManifestReader.Read(path);
        if (manifest?.Id != entry.Plugin.Id) return "插件身份不匹配。";
        if (manifest.MinHostApiVersion > HostProtocol.Version) return "插件需要更新版本的 Shortpad。";
        string iconPath = await GetIconPathAsync(path, manifest.Id);
        if (!IsValidSlot(table, slot)) return "目标面板或槽位已变更。";

        var data = new ButtonData
        {
            ButtonID = slot, Title = manifest.Name, Location = path, ImagePath = iconPath,
            Description = manifest.Description, ActionType = ActionType.LoadPlugin,
            CreateTime = DateTime.Now, LatestEditTime = DateTime.Now
        };
        bool saved = db.TryInsertActionIntoEmptySlot(data, table);
        if (saved)
        {
            try { new ActionPageDatabase().UpdateActionPageLastEditTime(table, slot / 100); }
            catch (System.Data.Common.DbException) { }
            AppStateManager.NotifyActionPageChanged(table);
        }
        return saved ? "已添加插件动作。" : "目标槽位已有动作。";
    }

    private static async Task<string> GetIconPathAsync(string path, string expectedId)
    {
        ImageSource icon = LucideIcons.Puzzle;
        try
        {
            var metadata = await Task.Run(() => ActionManager.SharedModuleLoader.InspectPluginFile(path));
            if (metadata.Id == expectedId && metadata.Icon is { Length: > 0 and <= 4194304 } bytes)
            {
                using var stream = new MemoryStream(bytes);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 96;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                icon = bitmap;
            }
        }
        catch (Exception)
        {
            // Icon inspection is optional. Keep the action usable if the host or decoder fails.
        }
        var icons = new IconManager();
        Directory.CreateDirectory(AppPathHelper.LocalIconsFolder);
        return icons.SaveIconToFile(icon) ?? "";
    }

    private static bool IsValidSlot(string table, int slot)
    {
        var scene = new ActionPageDatabase().GetAllSceneData().FirstOrDefault(s => s.SceneTag == table);
        int page = slot / 100, row = slot % 100 / 10, column = slot % 10;
        return scene is not null && page >= 0 && page < Math.Max(1, scene.SceneCount) &&
            row >= 1 && row <= (table == "_global" ? 3 : 4) && column is >= 1 and <= 4;
    }
}
