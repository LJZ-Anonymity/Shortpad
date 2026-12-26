using Shortpad.Managers.Platform;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using System.Windows.Media;
using Shortpad.Search;

namespace Shortpad.Services.Search;

internal sealed record ApplicationSearchTarget(string Location, bool IsUwp, ImageSource? Icon = null, Shortpad.Models.AppInfo? Info = null)
{
    public ImageSource? ResolvedIcon => Icon ?? Info?.Icon;
}
internal sealed record WindowSearchTarget(ButtonData? Action, string? Table, ApplicationSearchTarget? Application,
    OpenWindowTarget? Window = null);

internal sealed class ActionSearchProvider(
    Func<string, CancellationToken, List<(ButtonData Data, string TableName)>> read) : ISearchProvider<WindowSearchTarget>
{
    public string Id => "actions";
    public IEnumerable<SearchCandidate<WindowSearchTarget>> GetCandidates(string query, CancellationToken cancellationToken)
    {
        foreach (var (data, table) in read(query, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            yield return new($"{table.Length}:{table}:{data.ButtonID}", data.Title, "Shortpad动作", new(data, table, null));
        }
    }
}

internal sealed class ApplicationSearchProvider(Func<IReadOnlyList<ApplicationSearchTargetInfo>> snapshot)
    : ISearchProvider<WindowSearchTarget>
{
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

internal sealed class WindowsSearchService
{
    private static readonly SearchSnapshotCache<List<(ButtonData Data, string TableName)>> Actions = new(token =>
    {
        using var database = new ButtonDatabase();
        return database.GetAllButtons(token);
    });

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
        this.windows = new([new OpenWindowProvider(windows ?? OpenWindowSearch.Snapshot)]);
    }

    internal bool HasWarmActions => Actions.IsReady;
    internal static List<(ButtonData Data, string TableName)> GetActionSnapshot(CancellationToken token) => Actions.Get(token);
    internal static void InvalidateActions()
    {
        Actions.Invalidate();
        if (System.Windows.Application.Current is App app) app.ReloadRadial();
    }
    internal static Task WarmActionsAsync() => Task.Run(() => Actions.Get(CancellationToken.None));

    private static IReadOnlyList<ApplicationSearchTargetInfo> ReadyApplications()
    {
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
