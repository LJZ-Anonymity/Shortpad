namespace Shortpad.Platform.Processes;

public static class ProcessNameNormalizer
{
    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        string name = Path.GetFileName(input.Trim().Trim('"'));
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        return name.Trim().ToLowerInvariant();
    }
}
