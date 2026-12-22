using Shortpad.Database.Core;
using Shortpad.Helpers.Common;
using System.IO;

namespace Shortpad.Managers;

/// <summary>
/// 进程场景的内存索引。进程场景只随场景配置变化，呼出时不应每次都查库；
/// 启动时和场景写入后刷新，呼出路径只做内存比较。
/// </summary>
internal static class ProcessSceneIndex
{
    private static readonly object Gate = new();
    private static volatile Dictionary<string, HashSet<string>> _sceneProcesses =
        new(StringComparer.OrdinalIgnoreCase);
    private static volatile bool _isLoaded;

    public static bool IsLoaded => _isLoaded;

    /// <summary>
    /// 从数据库重建索引。失败时保留旧数据但标记为不可用，调用方会回退到查询。
    /// </summary>
    public static bool Refresh()
    {
        try
        {
            var next = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var scene in new ActionPageDatabase().GetAllSceneData())
            {
                if (scene.SceneCount <= 0) continue;
                if (string.IsNullOrWhiteSpace(scene.SceneTag) || string.IsNullOrWhiteSpace(scene.SceneProcess))
                    continue;

                string normalized = NormalizeProcessPath(scene.SceneProcess);
                if (normalized.Length == 0) continue;

                if (!next.TryGetValue(scene.SceneTag.Trim(), out var paths))
                {
                    paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    next.Add(scene.SceneTag.Trim(), paths);
                }
                paths.Add(normalized);
            }

            lock (Gate)
            {
                _sceneProcesses = next;
                _isLoaded = true;
            }
            return true;
        }
        catch (Exception ex)
        {
            lock (Gate)
            {
                _isLoaded = false;
            }
            AppLog.Error("刷新进程场景索引失败", ex);
            return false;
        }
    }

    /// <summary>
    /// 按场景标签和规范化后的完整进程路径匹配。索引尚未就绪时返回 false。
    /// </summary>
    public static bool TryMatch(string processFileName, string normalizedProcessPath)
    {
        if (!_isLoaded) return false;
        var scenes = _sceneProcesses;
        return scenes.TryGetValue(processFileName, out var paths)
            && paths.Contains(normalizedProcessPath);
    }

    /// <summary>
    /// 规范化进程路径：去引号/空白、展开到绝对路径、去掉 \\?\ 前缀、统一分隔符。
    /// </summary>
    public static string NormalizeProcessPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        string p = path.Trim().Trim('"');

        try
        {
            p = Path.GetFullPath(p);
        }
        catch
        {
            return p.Replace('/', '\\');
        }

        if (p.StartsWith(@"\\?\", StringComparison.Ordinal))
            p = p.Substring(4);

        return p.Replace('/', '\\');
    }
}
