using System.Collections.Concurrent;
using ToolGood.Words.Pinyin;

namespace Shortpad.Search;

public sealed record SearchCandidate<T>(string Id, string Title, string Subtitle, T Value,
    IReadOnlyList<string>? Aliases = null);

public sealed record SearchResult<T>(string Id, string ProviderId, string Title, string Subtitle,
    int Score, T Value);

public interface ISearchProvider<T>
{
    string Id { get; }
    IEnumerable<SearchCandidate<T>> GetCandidates(string query, CancellationToken cancellationToken);
}

public static class SearchMatcher
{
    private static readonly ConcurrentDictionary<string, (string Full, string Initials)> PinyinCache = new(StringComparer.Ordinal);
    private static readonly Queue<string> PinyinOrder = new();
    private static readonly object PinyinGate = new();
    private const int PinyinCacheLimit = 4096;

    private static (string Full, string Initials) GetPinyin(string title)
    {
        if (PinyinCache.TryGetValue(title, out var cached)) return cached;
        var value = (WordsHelper.GetPinyin(title, false), WordsHelper.GetFirstPinyin(title));
        lock (PinyinGate)
        {
            if (PinyinCache.TryGetValue(title, out cached)) return cached;
            PinyinCache[title] = value;
            PinyinOrder.Enqueue(title);
            while (PinyinOrder.Count > PinyinCacheLimit)
                PinyinCache.TryRemove(PinyinOrder.Dequeue(), out _);
        }
        return value;
    }
    // Lower scores rank first. Aliases can contain independently supplied initials or transliterations.
    public static int? Score(string title, string query, IReadOnlyList<string>? aliases = null)
    {
        query = query.Trim();
        if (query.Length == 0 || string.IsNullOrWhiteSpace(title)) return null;
        int? best = Match(title, query);
        // Direct matches score 0–3. Transliterations and aliases add at least
        // 10, so they cannot improve this result.
        if (best is >= 0 and <= 3) return best;
        // Only transliterate Han titles for Latin queries. Keep the cache bounded.
        string latin = query.Replace(" ", string.Empty);
        if (latin.Length > 0 && latin.All(char.IsAsciiLetter) && title.Any(c => c is >= '㐀' and <= '鿿'))
        {
            var pinyin = GetPinyin(title);
            int? full = Match(pinyin.Full, latin);
            int? initials = Match(pinyin.Initials, latin);
            if (full.HasValue && (best == null || full.Value + 10 < best)) best = full.Value + 10;
            if (initials.HasValue && (best == null || initials.Value + 10 < best)) best = initials.Value + 10;
        }
        if (aliases != null)
            foreach (string alias in aliases)
                if (Match(alias, query) is int score && (best == null || score + 10 < best))
                    best = score + 10;
        return best;
    }

    private static int? Match(string title, string query)
    {
        if (title.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (title.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1 && words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase))) return 3;
        if (query.Length < 2) return null;
        int position = 0, gaps = 0, previous = -1;
        Span<char> needle = stackalloc char[1];
        foreach (char c in query)
        {
            if (char.IsWhiteSpace(c)) continue;
            needle[0] = c;
            int offset = title.AsSpan(position).IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (offset < 0) return null;
            int found = position + offset;
            if (previous >= 0) gaps += found - previous - 1;
            previous = found;
            position = found + 1;
        }
        return previous < 0 ? null : 20 + Math.Min(gaps, 1000);
    }
}

public sealed class SearchEngine<T>(IEnumerable<ISearchProvider<T>> providers)
{
    private readonly ISearchProvider<T>[] _providers = providers.ToArray();

    public IReadOnlyList<SearchResult<T>> Query(string query, int limit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || limit <= 0) return [];
        query = query.Trim();
        limit = Math.Min(limit, 100);
        var comparer = Comparer<SearchResult<T>>.Create((a, b) =>
        {
            int c = a.Score.CompareTo(b.Score);
            if (c != 0) return c;
            c = StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title);
            if (c != 0) return c;
            c = StringComparer.Ordinal.Compare(a.ProviderId, b.ProviderId);
            return c != 0 ? c : StringComparer.Ordinal.Compare(a.Id, b.Id);
        });
        var top = new SortedSet<SearchResult<T>>(comparer);
        var byId = new Dictionary<string, SearchResult<T>>(StringComparer.Ordinal);
        foreach (var provider in _providers)
        {
            if (cancellationToken.IsCancellationRequested) return [];
            foreach (var candidate in provider.GetCandidates(query, cancellationToken))
            {
                if (cancellationToken.IsCancellationRequested) return [];
                int? score = SearchMatcher.Score(candidate.Title, query, candidate.Aliases);
                if (score == null) continue;
                string id = provider.Id.Length + ":" + provider.Id + ":" + candidate.Id;
                var result = new SearchResult<T>(id, provider.Id, candidate.Title, candidate.Subtitle, score.Value, candidate.Value);
                if (byId.TryGetValue(id, out var existing))
                {
                    if (comparer.Compare(result, existing) >= 0) continue;
                    top.Remove(existing);
                }
                top.Add(result);
                byId[id] = result;
                if (top.Count > limit)
                {
                    var last = top.Max!;
                    top.Remove(last);
                    byId.Remove(last.Id);
                }
            }
        }
        // Superseded UI queries are normal. Never publish a partial result.
        return cancellationToken.IsCancellationRequested ? [] : top.ToArray();
    }
}
