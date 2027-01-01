namespace Shortpad.Platform.Processes;

public readonly record struct ProcessIdentity(string Name, string ExePath)
{
    public static readonly ProcessIdentity Unknown = new(string.Empty, string.Empty);
    public bool IsUnknown => string.IsNullOrEmpty(Name);
    public bool HasPath => !string.IsNullOrEmpty(ExePath);
}
