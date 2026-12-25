using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Managers.Platform;
using Shortpad.Models;
using Shortpad.Search;

namespace Shortpad.Services.Search;

internal sealed record ApplicationSearchTarget(string Location, bool IsUwp);
internal sealed record WindowSearchTarget(ButtonData? Action, string? Table, ApplicationSearchTarget? Application);

internal sealed class ActionSearchProvider(
    Func<string, CancellationToken, List<(ButtonData Data, string TableName)>> read) : ISearchProvider<WindowSearchTarget>
{
    public string Id => "actions";

    public IEnumerable<SearchCandidate<WindowSearchTarget>> GetCandidates(string query, CancellationToken cancellationToken)
    {
        foreach (var (data, table) in read(query, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new($"{table.Length}:{table}:{data.ButtonID}", data.Title, "Shortpad动作",
                new(data, table, null));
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
            cancellationToken.ThrowIfCancellationRequested();
            yield return new(app.Location, app.Name, "应用", new(null, null, new(app.Location, app.IsUwp)));
        }
    }
}

internal sealed record ApplicationSearchTargetInfo(string Name, string Location, bool IsUwp);

internal sealed class WindowsSearchService
{
    private static readonly Lazy<Task<IReadOnlyList<ApplicationSearchTargetInfo>>> Applications = new(() => Task.Run(async () =>
    {
        var apps = await new AppManager().LoadAllApplicationsAsync();
        return (IReadOnlyList<ApplicationSearchTargetInfo>)apps.Select(app =>
            new ApplicationSearchTargetInfo(app.Name, app.Location, app.Tag == "[Windows 商店应用]")).ToArray();
    }));

    private readonly SearchEngine<WindowSearchTarget> _engine;
    internal bool UsesSystemApplications { get; }

    internal WindowsSearchService(Func<string, CancellationToken, List<(ButtonData Data, string TableName)>>? read = null,
        Func<IReadOnlyList<ApplicationSearchTargetInfo>>? applications = null)
    {
        UsesSystemApplications = applications == null;
        _engine = new SearchEngine<WindowSearchTarget>([
            new ActionSearchProvider(read ?? ReadActions),
            new ApplicationSearchProvider(applications ?? ReadyApplications)
        ]);
    }

    private static List<(ButtonData Data, string TableName)> ReadActions(string _, CancellationToken token)
    {
        using var database = new ButtonDatabase();
        return database.GetAllButtons(token);
    }

    private static IReadOnlyList<ApplicationSearchTargetInfo> ReadyApplications()
    {
        var task = Applications.Value;
        return task.IsCompletedSuccessfully ? task.Result : [];
    }

    internal static Task EnsureApplicationsAsync() => Applications.Value;

    internal IReadOnlyList<SearchResult<WindowSearchTarget>> Query(string query, CancellationToken token)
        => _engine.Query(query, 50, token);
}
