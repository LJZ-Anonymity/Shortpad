namespace Shortpad.Plugins.Marketplace;

internal static class MarketVersionStatus
{
    internal static int? Compare(string available, string installed)
    {
        var a = available.Split('-', 2);
        var b = installed.Split('-', 2);
        if (!Version.TryParse(a[0], out var av) || !Version.TryParse(b[0], out var bv)) return null;
        int core = av.CompareTo(bv);
        if (core != 0) return core;
        if (a.Length == 1 || b.Length == 1) return (a.Length == 1).CompareTo(b.Length == 1);
        var left = a[1].Split('.');
        var right = b[1].Split('.');
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            bool ln = left[i].All(char.IsAsciiDigit), rn = right[i].All(char.IsAsciiDigit);
            int comparison;
            if (ln && rn)
            {
                string x = left[i].TrimStart('0'), y = right[i].TrimStart('0');
                comparison = x.Length.CompareTo(y.Length);
                if (comparison == 0) comparison = string.CompareOrdinal(x, y);
            }
            else if (ln != rn) comparison = ln ? -1 : 1;
            else comparison = string.CompareOrdinal(left[i], right[i]);
            if (comparison != 0) return comparison;
        }
        return left.Length.CompareTo(right.Length);
    }
}
