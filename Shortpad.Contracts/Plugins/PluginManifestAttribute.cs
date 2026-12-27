namespace Shortpad.Contracts.Plugins;

/// <summary>Optional assembly metadata that can be read without loading plugin code.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class PluginManifestAttribute(
    string id, string name, string version, string author, string description, int minHostApiVersion) : Attribute
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Version { get; } = version;
    public string Author { get; } = author;
    public string Description { get; } = description;
    public int MinHostApiVersion { get; } = minHostApiVersion;
}
