using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Managers;
using Shortpad.Platform.Files;
using Shortpad.Helpers.Common;
using System.IO;

namespace Shortpad.Services.Files;

internal static class FileActionFactory
{
    internal static ButtonData Create(string path, int slot, string iconPath)
    {
        if (!FileImportPath.TryNormalize(path, out string normalized)) throw new ArgumentException("文件路径无效。");
        string title = Path.GetFileNameWithoutExtension(normalized);
        if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileName(normalized);
        return new ButtonData
        {
            ButtonID = slot, Title = title, Location = normalized, ImagePath = iconPath,
            Data1 = false.ToString(), Data2 = true.ToString(), Data3 = "0",
            Description = "打开文件: " + title, ActionType = ActionType.OpenFile,
            CreateTime = DateTime.Now
        };
    }

    internal static string Save(string path, string table, int slot)
    {
        if (!File.Exists(path)) return "文件已不存在。";
        var pages = new ActionPageDatabase();
        var scene = pages.GetAllSceneData().FirstOrDefault(s => s.SceneName == table);
        int page = slot / 100, cell = slot % 100;
        int row = cell / 10, col = cell % 10;
        if (scene == null || page < 0 || page >= scene.SceneCount || row < 1 ||
            row > (table == "_global" ? 3 : 4) || col is < 1 or > 4)
            return "目标面板或槽位已变更，请重新选择。";

        var icons = new IconManager();
        string iconPath = "";
        try
        {
            var icon = IconManager.GetIcon(path);
            if (icon != null)
            {
                iconPath = icons.CheckCachedIcon(path);
                if (string.IsNullOrEmpty(iconPath)) iconPath = icons.SaveIconToFile(icon);
            }
        }
        catch { /* 图标获取失败不影响路径导入。 */ }
        if (!File.Exists(path)) return "文件已不存在。";
        var data = Create(path, slot, iconPath ?? "");
        data.LatestEditTime = DateTime.Now;
        var db = new ButtonDatabase();
        string result = db.TryInsertFileAction(data, table);
        if (result == "saved")
        {
            // 动作已提交。页面时间戳更新失败不得
            // 把导入报告为未保存，以免用户重复重试。
            try { pages.UpdateActionPageLastEditTime(table, page); }
            catch (Exception ex) { AppLog.Warn("更新面板时间失败：" + ex.GetType().Name); }
            try { AppStateManager.NotifyActionPageChanged(table); }
            catch (Exception ex) { AppLog.Warn("通知面板刷新失败：" + ex.GetType().Name); }
        }
        return result switch
        {
            "saved" => "已添加文件动作。",
            "duplicate" => "该面板已有同名或同路径动作，请选择其他面板。",
            _ => "槽位已被占用，请重新选择。"
        };
    }
}
