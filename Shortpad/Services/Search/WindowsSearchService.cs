using Shortpad.Platform.Interaction;
using Shortpad.Managers.Platform;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using System.Windows.Media;
using Shortpad.Search;
using Shortpad.Helpers.Common;
using System.Runtime.CompilerServices;

namespace Shortpad.Services.Search;

internal sealed record ApplicationSearchTarget(string Location, bool IsUwp, ImageSource? Icon = null, Shortpad.Models.AppInfo? Info = null)
{
    public ImageSource? ResolvedIcon => Icon ?? Info?.Icon;
}
internal sealed record WindowSearchTarget(ButtonData? Action, string? Table, ApplicationSearchTarget? Application,
    OpenWindowTarget? Window = null);

/// <summary>优先使用持久动作身份，旧数据或重复身份使用格位键。</summary>
internal sealed class ActionSearchProvider(
    Func<string, CancellationToken, List<(ButtonData Data, string TableName)>> read) : ISearchProvider<WindowSearchTarget>
{
    private readonly ConditionalWeakTable<List<(ButtonData Data, string TableName)>, HashSet<string>> identities = new();
    public string Id => "actions";
    public IEnumerable<SearchCandidate<WindowSearchTarget>> GetCandidates(string query, CancellationToken cancellationToken)
    {
        var rows = read(query, cancellationToken);
        var unique = identities.GetValue(rows, static snapshot => snapshot
            .Where(x => Guid.TryParseExact(x.Data.ActionUid, "N", out _))
            .GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => g.Key).ToHashSet(StringComparer.Ordinal));
        foreach (var (data, table) in rows)
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            string key = unique.Contains(data.ActionUid) ? "uid:" + data.ActionUid : $"slot:{table.Length}:{table}:{data.ButtonID}";
            yield return new(key, data.Title, "Shortpad动作", new(data, table, null));
        }
    }
}

internal sealed class ApplicationSearchProvider(Func<IReadOnlyList<ApplicationSearchTargetInfo>> snapshot)
    : ISearchProvider<WindowSearchTarget>
{
    // 应用快照由外部传入，便于测试替换，也避免搜索时在 UI 线程重新枚举开始菜单。
    public string Id => "applications";
    public IEnumerable<SearchCandidate<WindowSearchTarget>> GetCandidates(string query, CancellationToken cancellationToken)
    {
        foreach (var app in snapshot())
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            yield return new(app.Location, app.Name, "应用", new(null, null, new(app.Location, app.IsUwp, app.Icon, app.Info)));
        }
    }
}

internal sealed record ApplicationSearchTargetInfo(string Name, string Location, bool IsUwp, ImageSource? Icon = null, Shortpad.Models.AppInfo? Info = null);

internal sealed class OpenWindowProvider(Func<CancellationToken, IReadOnlyList<OpenWindowTarget>> snapshot)
    : ISearchProvider<WindowSearchTarget>
{
    // 窗口键包含句柄和进程号；窗口句柄可能被复用，因此不能只按句柄识别。
    public string Id => "windows";
    public IEnumerable<SearchCandidate<WindowSearchTarget>> GetCandidates(string query, CancellationToken cancellationToken)
    {
        foreach (var window in snapshot(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            yield return new($"{window.Handle}:{window.ProcessId}", window.Title, "窗口 · " + window.ProcessName,
                new(null, null, null, window), [window.ProcessName]);
        }
    }
}

/// <summary>
/// 统一搜索入口：分别维护动作库、应用列表和可见窗口三份快照，并按作用域查询。
/// 动作缓存数据变更后需显式失效，同时通知轮盘重载。
/// </summary>
internal sealed class WindowsSearchService
{
    // 动作快照惰性加载并缓存，通过 InvalidateActions 在数据库写入后刷新。
    private static readonly SearchSnapshotCache<List<(ButtonData Data, string TableName)>> Actions = new(token =>
    {
        var database = new ButtonDatabase();
        return database.GetAllButtons(token);
    });

    // 应用列表加载较慢，使用异步快照缓存；搜索路径只读取已就绪结果。
    private static readonly AsyncSnapshotCache<IReadOnlyList<ApplicationSearchTargetInfo>> Applications = new(async () =>
    {
        var apps = await new AppManager().LoadAllApplicationsAsync();
        return (IReadOnlyList<ApplicationSearchTargetInfo>)apps.Select(app =>
            new ApplicationSearchTargetInfo(app.Name, app.Location, app.Tag == "[Windows 商店应用]", Info: app)).ToArray();
    });

    private readonly SearchEngine<WindowSearchTarget> actions, applications, windows;
    internal bool UsesSystemApplications { get; }

    internal WindowsSearchService(Func<string, CancellationToken, List<(ButtonData Data, string TableName)>>? read = null,
        Func<IReadOnlyList<ApplicationSearchTargetInfo>>? applications = null,
        Func<CancellationToken, IReadOnlyList<OpenWindowTarget>>? windows = null)
    {
        UsesSystemApplications = applications == null;
        this.actions = new([new ActionSearchProvider(read ?? ((_, token) => Actions.Get(token)))]);
        this.applications = new([new ApplicationSearchProvider(applications ?? ReadyApplications)]);
        this.windows = new([new OpenWindowProvider(windows ?? OpenWindowSearches.Current.Snapshot)]);
    }

    internal bool HasWarmActions => Actions.IsReady;
    internal static List<(ButtonData Data, string TableName)> GetActionSnapshot(CancellationToken token) => Actions.Get(token);
    internal static void InvalidateActions()
    {
        Actions.Invalidate();
        // 轮盘动作目录与搜索结果共享动作数据，失效时一并刷新。
        try
        {
            if (System.Windows.Application.Current is App app) app.ReloadRadial();
        }
        catch (Exception ex) { AppLog.Warn("通知轮盘重载失败：" + ex.GetType().Name); }
    }
    internal static Task WarmActionsAsync() => Task.Run(() => Actions.Get(CancellationToken.None));

    private static IReadOnlyList<ApplicationSearchTargetInfo> ReadyApplications()
    {
        // 结算尚未完成时不阻塞搜索线程，先返回空结果并等待后台预热完成。
        return Applications.TryGet(out var apps) ? apps! : [];
    }

    internal static void InvalidateApplications() => Applications.Invalidate();
    internal static bool ApplicationsReady => Applications.TryGet(out _);
    internal static Task EnsureApplicationsAsync() => Applications.GetAsync();
    internal static Task<IReadOnlyList<ApplicationSearchTargetInfo>> GetApplicationsAsync() => Applications.GetAsync();

    internal IReadOnlyList<SearchResult<WindowSearchTarget>> Query(string input, CancellationToken token)
    {
        var query = ScopedSearchQuery.Parse(input);
        return query.Scope switch
        {
            SearchScope.Actions => actions.Query(query.Text, 50, token),
            SearchScope.Applications => applications.Query(query.Text, 50, token),
            SearchScope.Windows => windows.Query(query.Text, 50, token),
            _ => []
        };
    }
}
