namespace Shortpad.Platform.Storage;

public sealed record AppDataPaths(string Root)
{
    public string Database => Path.Combine(Root, "Database");
    public string Images => Path.Combine(Root, "Images");
    public string LocalIcons => Path.Combine(Images, "LocalIcons");
    public string BackgroundImages => Path.Combine(Images, "BackgroundImages");
    public string SharedAppearance => Path.Combine(Images, "SharedAppearance");
    public string TempData => Path.Combine(Root, "TempData");
    public string PluginData => Path.Combine(Root, "PluginData");

    public static string PluginDirectory(string programRoot) => Path.Combine(programRoot, "Plugins");

    public static string? ReadConfiguredRoot(IEnumerable<string> lines)
    {
        string? value = lines.Select(line => line.Trim()).FirstOrDefault(line =>
            line.Length > 0 && !line.StartsWith('#') && !line.StartsWith("//", StringComparison.Ordinal));
        if (value == null) return null;
        int equals = value.IndexOf('=');
        if (equals > 0 && value[..equals].Trim().Equals("path", StringComparison.OrdinalIgnoreCase))
            value = value[(equals + 1)..].Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static string ResolveRoot(string programRoot, string configuredRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredRoot);
        string candidate = configuredRoot.Trim();
        return Path.GetFullPath(Path.IsPathRooted(candidate) ? candidate : Path.Combine(programRoot, candidate));
    }
}
