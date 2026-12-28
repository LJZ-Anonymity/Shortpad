namespace Shortpad.Search;

public enum SearchScope { Actions, Applications, Windows, ScopePicker, Help }

public sealed record SearchPrefix(SearchScope Scope, string Label, string Symbol, string Alias);

public readonly record struct ScopedSearchQuery(SearchScope Scope, string Text)
{
    // 在此添加或替换定义即可支持更多搜索范围及未来的用户设置。
    public static IReadOnlyList<SearchPrefix> Prefixes { get; } =
    [
        new(SearchScope.Applications, "系统应用", "#", "/app"),
        new(SearchScope.Windows, "已打开窗口", "@", "/win")
    ];

    private static string NormalizeLeadingSymbol(string text) => text.Length == 0 ? text : text[0] switch
    {
        '＃' => "#" + text[1..], '＠' => "@" + text[1..], '＊' => "*" + text[1..],
        '／' => "/" + text[1..], '？' => "?" + text[1..], '＼' => @"\" + text[1..], _ => text
    };

    public static ScopedSearchQuery Parse(string? input)
    {
        string text = NormalizeLeadingSymbol((input ?? "").TrimStart());
        if (text.Length >= 2 && text[0] == '\\' && "#@*/?".Contains(text[1]))
            return new(SearchScope.Actions, text[1..].Trim());
        if (text.TrimEnd() == "/") return new(SearchScope.ScopePicker, "");
        if (text.TrimEnd() == "?") return new(SearchScope.Help, "");
        foreach (var prefix in Prefixes)
        {
            if (text.StartsWith(prefix.Symbol, StringComparison.Ordinal))
                return new(prefix.Scope, text[prefix.Symbol.Length..].Trim());
            if (text.StartsWith(prefix.Alias, StringComparison.OrdinalIgnoreCase) &&
                (text.Length == prefix.Alias.Length || char.IsWhiteSpace(text[prefix.Alias.Length])))
                return new(prefix.Scope, text[prefix.Alias.Length..].Trim());
        }
        if (text.StartsWith('*')) return new(SearchScope.Windows, text[1..].Trim());
        return new(SearchScope.Actions, text.Trim());
    }
}

// 代次用于阻止失效前已开始的加载在失效后发布结果。
public sealed class SearchSnapshotCache<T>(Func<CancellationToken, T> load) where T : class
{
    private readonly object sync = new();
    private readonly SemaphoreSlim loading = new(1, 1);
    private T? snapshot;
    private long generation;
    public bool IsReady { get { lock (sync) return snapshot != null; } }
    public void Invalidate() { lock (sync) { generation++; snapshot = null; } }

    public T Get(CancellationToken token)
    {
        lock (sync)
        {
            token.ThrowIfCancellationRequested();
            if (snapshot != null) return snapshot;
        }
        loading.Wait(token);
        try
        {
            while (true)
            {
                long version;
                lock (sync)
                {
                    token.ThrowIfCancellationRequested();
                    if (snapshot != null) return snapshot;
                    version = generation;
                }
                T loaded = load(token);
                lock (sync)
                {
                    token.ThrowIfCancellationRequested();
                    if (version != generation) continue;
                    return snapshot = loaded;
                }
            }
        }
        finally { loading.Release(); }
    }
}
